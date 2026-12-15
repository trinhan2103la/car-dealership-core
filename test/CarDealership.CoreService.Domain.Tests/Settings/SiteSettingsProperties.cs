using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using FsCheck;
using FsCheck.Fluent;
using Xunit;

namespace CarDealership.CoreService.Settings.Properties;

/// <summary>
/// Property 20 (task 4.11, Req 16.1–16.4), phần thuần: payload Website_Setting được chấp nhận KHI VÀ CHỈ KHI mọi khóa thuộc schema
/// và mọi giá trị hợp lệ; tập khóa lỗi đúng bằng tập khóa sai. Dữ liệu sinh THEO CẤU TRÚC (biết trước khóa nào sai) nên đặc tả độc
/// lập với validator. Phần "giá trị đang lưu không đổi khi bị từ chối" chạy trên DB thật: <c>SiteSettingsStoredValueProperties</c>.
/// </summary>
public class SiteSettingsProperties
{
    private sealed record Case(string Json, HashSet<string> BadKeys);

    private sealed record Entry(string Key, JsonNode? Value, bool Bad);

    private static Config Runs(int n) => Config.QuickThrowOnFailure.WithMaxTest(n);

    private static Gen<List<T>> Seq<T>(IEnumerable<Gen<T>> gens) =>
        gens.Aggregate(Gen.Constant(new List<T>()), (acc, g) => from list in acc from x in g select new List<T>(list) { x });

    // ---------------------------------------------------------------- giá trị theo từng kiểu khóa (đúng/sai biết trước)

    private static Gen<Entry> Text(SiteSettingKey key) => Gen.Frequency(
        (4, from n in Gen.Choose(1, key.MaxLength) select new Entry(key.Name, JsonValue.Create(new string('x', n)), false)),
        (1, Gen.Constant(new Entry(key.Name, null, false))),
        (2, from n in Gen.Choose(key.MaxLength + 1, key.MaxLength + 30) select new Entry(key.Name, JsonValue.Create(new string('x', n)), true)),
        (1, Gen.Constant(new Entry(key.Name, JsonValue.Create(42), true))));

    private static readonly string[] BadUrls =
        { "http://example.com/a", "ftp://example.com/a", "example.com/a", "https://", "not a url", "https://exa mple.com" };

    private static Gen<Entry> Url(SiteSettingKey key) => Gen.Frequency(
        (4, from n in Gen.Choose(0, 200) select new Entry(key.Name, JsonValue.Create("https://example.com/" + new string('p', n)), false)),
        (1, Gen.Constant(new Entry(key.Name, null, false))),
        (2, from u in Gen.Elements(BadUrls) select new Entry(key.Name, JsonValue.Create(u), true)),
        (1, Gen.Constant(new Entry(key.Name, JsonValue.Create("https://example.com/" + new string('p', 2040)), true))));

    private static Gen<Entry> Hotline(SiteSettingKey key) => Gen.Frequency(
        (4, from v in Gen.Elements("0912345678", "+84912345678", "091-234-5678", "84 912 345 678") select new Entry(key.Name, JsonValue.Create(v), false)),
        (2, from v in Gen.Elements("12345", "abc", "09123456789", "+8491234567") select new Entry(key.Name, JsonValue.Create(v), true)));

    private static Gen<Entry> Email(SiteSettingKey key) => Gen.Frequency(
        (4, from v in Gen.Elements("lienhe@example.com", "a.b+c@mail.example.vn") select new Entry(key.Name, JsonValue.Create(v), false)),
        (2, from v in Gen.Elements("bad", "a@b", "a b@c.vn", "@c.vn") select new Entry(key.Name, JsonValue.Create(v), true)));

    private static JsonNode GoodBanner(int i) => new JsonObject { ["imageUrl"] = $"https://cdn.example.com/{i}.webp", ["title"] = "T" };

    private static JsonNode BadBanner(int i) => (i % 3) switch
    {
        0 => new JsonObject { ["title"] = "thiếu ảnh" },
        1 => new JsonObject { ["imageUrl"] = "http://cdn.example.com/x.webp" },
        _ => new JsonObject { ["imageUrl"] = "https://cdn.example.com/x.webp", ["extra"] = 1 },
    };

    private static Gen<Entry> Banners(SiteSettingKey key) => Gen.Frequency(
        (4, from n in Gen.Choose(0, SiteSettingsConsts.BannersMaxCount)
            select new Entry(key.Name, new JsonArray(Enumerable.Range(0, n).Select(GoodBanner).ToArray()), false)),
        (1, Gen.Constant(new Entry(key.Name, null, false))),
        (2, from n in Gen.Choose(SiteSettingsConsts.BannersMaxCount + 1, SiteSettingsConsts.BannersMaxCount + 4)
            select new Entry(key.Name, new JsonArray(Enumerable.Range(0, n).Select(GoodBanner).ToArray()), true)),
        (2, from i in Gen.Choose(0, 5) from pos in Gen.Choose(0, 3)
            select new Entry(key.Name, new JsonArray(Enumerable.Range(0, 4).Select(p => p == pos ? BadBanner(i) : GoodBanner(p)).ToArray()), true)));

    private static JsonNode GoodLink(int i) => new JsonObject { ["network"] = $"n{i}", ["url"] = $"https://social.example.com/{i}" };

    private static Gen<Entry> SocialLinks(SiteSettingKey key) => Gen.Frequency(
        (4, from n in Gen.Choose(0, SiteSettingsConsts.SocialLinksMaxCount)
            select new Entry(key.Name, new JsonArray(Enumerable.Range(0, n).Select(GoodLink).ToArray()), false)),
        (2, from n in Gen.Choose(SiteSettingsConsts.SocialLinksMaxCount + 1, SiteSettingsConsts.SocialLinksMaxCount + 4)
            select new Entry(key.Name, new JsonArray(Enumerable.Range(0, n).Select(GoodLink).ToArray()), true)),
        (2, from pos in Gen.Choose(0, 2)
            select new Entry(key.Name, new JsonArray(Enumerable.Range(0, 3).Select(p => p == pos
                ? (JsonNode)new JsonObject { ["network"] = "zalo" }
                : GoodLink(p)).ToArray()), true)));

    private static Gen<Entry?> ForKey(SiteSettingKey key)
    {
        var present = key.Kind switch
        {
            SiteSettingKind.Text => Text(key),
            SiteSettingKind.HttpsUrl => Url(key),
            SiteSettingKind.Hotline => Hotline(key),
            SiteSettingKind.Email => Email(key),
            SiteSettingKind.BannerList => Banners(key),
            _ => SocialLinks(key),
        };
        return Gen.Frequency((1, Gen.Constant<Entry?>(null)), (5, present.Select(e => (Entry?)e)));
    }

    private static readonly Gen<Case> Cases =
        from entries in Seq(SiteSettingsSchema.Keys.Select(ForKey))
        from unknownCount in Gen.Frequency((3, Gen.Constant(0)), (1, Gen.Choose(1, 2)))
        from unknown in Gen.Elements("theme", "adminPassword", "secret", "extra").ArrayOf(unknownCount)
        select Build(entries.Where(e => e is not null).Select(e => e!).ToList(), unknown.Distinct().ToList());

    private static Case Build(List<Entry> entries, List<string> unknown)
    {
        var root = new JsonObject();
        var bad = new HashSet<string>(StringComparer.Ordinal);
        foreach (var e in entries)
        {
            // Node JSON chỉ có một cha: nhân bản để FsCheck dùng lại giá trị khi shrink.
            root[e.Key] = e.Value is null ? null : JsonNode.Parse(e.Value.ToJsonString());
            if (e.Bad)
            {
                bad.Add(e.Key);
            }
        }

        foreach (var u in unknown)
        {
            root[u] = "x";
            bad.Add(u);
        }

        return new Case(root.ToJsonString(), bad);
    }

    private static string TopLevel(string member) => Regex.Match(member, @"^[^\[.]+").Value;

    [Fact]
    public void Accepted_iff_every_key_is_in_schema_and_valid_and_errors_equal_the_bad_keys()
    {
        Check.One(Runs(2000), Prop.ForAll(Cases.ToArbitrary(), c =>
        {
            var result = SiteSettingsValidator.Validate(JsonDocument.Parse(c.Json).RootElement);
            var actual = result.Errors.Members.Select(TopLevel).ToHashSet(StringComparer.Ordinal);

            return result.IsValid == (c.BadKeys.Count == 0)
                   && actual.SetEquals(c.BadKeys)
                   && (result.IsValid ? result.Errors.Count == 0 : result.Value is null);
        }));
    }

    [Fact]
    public void Accepted_payload_survives_a_store_roundtrip_unchanged()
    {
        Check.One(Runs(500), Prop.ForAll(Cases.ToArbitrary(), c =>
        {
            var result = SiteSettingsValidator.Validate(JsonDocument.Parse(c.Json).RootElement);
            if (!result.IsValid)
            {
                return true;
            }

            var stored = SiteSettingsJson.Write(result.Value!);
            return SiteSettingsJson.Write(SiteSettingsJson.Read(stored)) == stored;
        }));
    }
}