using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using FsCheck;
using FsCheck.Fluent;
using Xunit;
using Check = FsCheck.Check;

namespace CarDealership.CoreService.Audit;

/// <summary>
/// Property 22 (task 9.12, Req 17.1, 17.2, 17.5, 16.10, 16.11): với mọi cặp ảnh chụp trước/sau (kể cả tạo mới = trước null,
/// xóa = sau null, và trường nhạy cảm viết hoa/thường lẫn lộn):
/// 1. diff rỗng ⇔ không trường nào đổi (thiếu khóa và giá trị null là như nhau);
/// 2. tập trường trong diff = tập trường đổi, mỗi trường đúng một lần;
/// 3. trường thường mang đúng before/after; trường nhạy cảm chỉ có tên (before/after null, JSON chỉ có khóa <c>field</c>,
///    giá trị không bao giờ xuất hiện trong JSON).
/// Mô hình tham chiếu so sánh bằng <see cref="object.Equals(object?, object?)"/> trên miền giá trị nhỏ (int, string, bool, null)
/// mà ở đó bằng nhau theo .NET trùng bằng nhau theo JSON.
/// </summary>
public class AuditDiffProperties
{
    private static Config Runs(int n) => Config.QuickThrowOnFailure.WithMaxTest(n);

    private static readonly string[] NormalFields = { "name", "slug", "order", "status", "isFeatured", "description" };
    private static readonly string[] SensitiveFields = { "password", "PasswordHash", "securityStamp", "TOKEN", "secret" };

    private static readonly Gen<object?> NormalValue = Gen.Elements<object?>(null, 0, 1, 2, "a", "b", "", "Toyota", true, false);

    private static readonly Gen<int> SecretId = Gen.Choose(1, 1_000_000);

    private static Gen<Dictionary<string, object?>> Snapshot() =>
        from normalPresent in Gen.Elements(true, false).ArrayOf(NormalFields.Length)
        from normalValues in NormalValue.ArrayOf(NormalFields.Length)
        from sensitivePresent in Gen.Elements(true, false).ArrayOf(SensitiveFields.Length)
        from sensitiveValues in Gen.Frequency(
                (1, Gen.Constant<object?>(null)),
                (4, SecretId.Select(i => (object?)$"SECRET-{i}")))
            .ArrayOf(SensitiveFields.Length)
        select BuildSnapshot(normalPresent, normalValues, sensitivePresent, sensitiveValues);

    private static Dictionary<string, object?> BuildSnapshot(
        bool[] normalPresent, object?[] normalValues, bool[] sensitivePresent, object?[] sensitiveValues)
    {
        var snap = new Dictionary<string, object?>();
        for (var i = 0; i < NormalFields.Length; i++)
        {
            if (normalPresent[i]) snap[NormalFields[i]] = normalValues[i];
        }
        for (var i = 0; i < SensitiveFields.Length; i++)
        {
            if (sensitivePresent[i]) snap[SensitiveFields[i]] = sensitiveValues[i];
        }
        return snap;
    }

    /// <summary>Cặp (trước, sau); 1/6 là tạo mới, 1/6 là xóa; 1/6 là "sau = bản sao của trước" để ca diff rỗng đủ dày.</summary>
    private static readonly Arbitrary<(Dictionary<string, object?>? Before, Dictionary<string, object?>? After)> Pairs =
        Gen.Frequency(
                (3, from b in Snapshot() from a in Snapshot() select ((Dictionary<string, object?>?)b, (Dictionary<string, object?>?)a)),
                (1, from b in Snapshot() select ((Dictionary<string, object?>?)b, (Dictionary<string, object?>?)new Dictionary<string, object?>(b))),
                (1, from a in Snapshot() select ((Dictionary<string, object?>?)null, (Dictionary<string, object?>?)a)),
                (1, from b in Snapshot() select ((Dictionary<string, object?>?)b, (Dictionary<string, object?>?)null)))
            .ToArbitrary();

    private static object? ValueOf(IReadOnlyDictionary<string, object?>? snap, string field) =>
        snap != null && snap.TryGetValue(field, out var v) ? v : null;

    private static HashSet<string> ChangedFields(IReadOnlyDictionary<string, object?>? before, IReadOnlyDictionary<string, object?>? after)
    {
        var keys = (before?.Keys ?? Enumerable.Empty<string>()).Concat(after?.Keys ?? Enumerable.Empty<string>());
        return keys.Where(k => !Equals(ValueOf(before, k), ValueOf(after, k))).ToHashSet(StringComparer.Ordinal);
    }

    private static bool IsSensitive(string field) =>
        AuditDiff.SensitiveFields.Contains(field);

    [Fact]
    public void Diff_is_empty_if_and_only_if_nothing_changed()
    {
        Check.One(Runs(2000), Prop.ForAll(Pairs, p =>
            AuditDiff.Compute(p.Before, p.After).Count == 0 == (ChangedFields(p.Before, p.After).Count == 0)));
    }

    [Fact]
    public void Diff_fields_are_exactly_the_changed_fields_each_once()
    {
        Check.One(Runs(2000), Prop.ForAll(Pairs, p =>
        {
            var fields = AuditDiff.Compute(p.Before, p.After).Select(c => c.Field).ToList();
            return fields.Count == fields.Distinct(StringComparer.Ordinal).Count()
                   && fields.ToHashSet(StringComparer.Ordinal).SetEquals(ChangedFields(p.Before, p.After));
        }));
    }

    [Fact]
    public void Normal_fields_carry_before_and_after_values()
    {
        Check.One(Runs(2000), Prop.ForAll(Pairs, p =>
            AuditDiff.Compute(p.Before, p.After)
                .Where(c => !IsSensitive(c.Field))
                .All(c => !c.Sensitive
                          && Json(c.Before) == JsonSerializer.Serialize(ValueOf(p.Before, c.Field))
                          && Json(c.After) == JsonSerializer.Serialize(ValueOf(p.After, c.Field)))));
    }

    [Fact]
    public void Sensitive_fields_are_recorded_by_name_only_and_their_values_never_reach_the_json()
    {
        Check.One(Runs(2000), Prop.ForAll(Pairs, p =>
        {
            var changes = AuditDiff.Compute(p.Before, p.After);
            var json = AuditDiff.ToJson(changes);
            using var doc = JsonDocument.Parse(json);
            var entries = doc.RootElement.EnumerateArray().ToList();

            var sensitiveOk = changes.Where(c => IsSensitive(c.Field))
                .All(c => c.Sensitive && c.Before is null && c.After is null);
            var jsonShapeOk = entries.Count == changes.Count && entries.All(e =>
            {
                var field = e.GetProperty("field").GetString()!;
                var names = e.EnumerateObject().Select(x => x.Name).ToList();
                return IsSensitive(field)
                    ? names.SequenceEqual(new[] { "field" })
                    : names.SequenceEqual(new[] { "field", "before", "after" });
            });
            var noSecretValue = !json.Contains("SECRET-", StringComparison.Ordinal);
            return sensitiveOk && jsonShapeOk && noSecretValue;
        }));
    }

    private static string Json(System.Text.Json.Nodes.JsonNode? node) => node?.ToJsonString() ?? "null";
}
