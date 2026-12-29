using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using FsCheck;
using FsCheck.Fluent;
using Microsoft.EntityFrameworkCore;
using Shouldly;
using Xunit;

namespace CarDealership.CoreService.Leads;

/// <summary>
/// Property 7 (task 7.5, Req 5.10, 5.13): với lịch sử Lead sinh ngẫu nhiên (2 số điện thoại, 2 loại, CarModel null/A/B, trạng
/// thái gồm Spam, thời điểm tạo quanh biên 24 giờ) và một Lead mới, <see cref="DuplicateDetector.FindOriginalAsync"/> trên
/// PostgreSQL thật trả đúng bản gốc của hàm tham chiếu (Lead KHÔNG Spam, cùng số, cùng loại, cùng CarModel kể cả null, tạo trong
/// 24 giờ gồm biên, mới nhất). Thêm Lead Spam ngẫu nhiên vào lịch sử không bao giờ đổi kết quả. Số vòng giảm (DB): 40.
/// </summary>
[Collection(CoreServiceTestConsts.CollectionDefinitionName)]
[Trait("Category", "Integration")]
public class DuplicateDetectorProperties : LeadTestBase
{
    private const int Rounds = 40;
    private static readonly string[] Phones = { "+84912345678", "+84987654321" };
    private static readonly LeadType[] Types = { LeadType.Consultation, LeadType.ShowroomContact };
    private static readonly Guid ModelA = Guid.Parse("3a24dae8-0000-0000-0000-00000000000a");
    private static readonly Guid ModelB = Guid.Parse("3a24dae8-0000-0000-0000-00000000000b");
    private static readonly Guid?[] Models = { null, ModelA, ModelB };
    private static readonly TimeSpan[] Ages =
    {
        TimeSpan.Zero, TimeSpan.FromMinutes(5), TimeSpan.FromHours(12), TimeSpan.FromSeconds(24 * 3600 - 1),
        TimeSpan.FromHours(24), TimeSpan.FromSeconds(24 * 3600 + 1), TimeSpan.FromHours(30), TimeSpan.FromDays(3),
    };

    public sealed record Spec(int Phone, int Type, int Model, int Age, bool Spam)
    {
        public override string ToString() => $"({Phone},{Types[Type]},{Model},{Ages[Age]},{(Spam ? "Spam" : "New")})";
    }

    private static readonly Gen<Spec> SpecGen =
        from p in Gen.Choose(0, Phones.Length - 1)
        from t in Gen.Choose(0, Types.Length - 1)
        from m in Gen.Choose(0, Models.Length - 1)
        from a in Gen.Choose(0, Ages.Length - 1)
        from s in Gen.Frequency((2, Gen.Constant(true)), (5, Gen.Constant(false)))
        select new Spec(p, t, m, a, s);

    private async Task<(Guid Id, DateTime CreatedAt)> InsertAsync(Spec spec, DateTime now, int order)
    {
        // CreationTime do ABP lấy từ IClock lúc lưu; lệch thêm `order` mili giây để thứ tự "mới nhất" xác định duy nhất,
        // trừ biên đúng 24 giờ được giữ chính xác (order = 0 cho tuổi 24h).
        var age = Ages[spec.Age];
        var created = now - age - (age == TimeSpan.FromHours(24) ? TimeSpan.Zero : TimeSpan.FromMilliseconds(order));
        TestClock.Set(created);
        var input = new LeadInput(Types[spec.Type], "Khách Thử", Phones[spec.Phone], null, null, Models[spec.Model], null, null);
        var lead = Lead.Create(Guid.NewGuid(), "LD-" + Guid.NewGuid().ToString("N")[..10].ToUpperInvariant(), input,
            Phones[spec.Phone], created, spam: spec.Spam);
        await WithDbAsync(async db =>
        {
            db.Leads.Add(lead);
            return await db.SaveChangesAsync();
        });
        return (lead.Id, created);
    }

    private async Task<Guid?> DetectAsync(int phone, int type, int model, DateTime now)
    {
        TestClock.Set(now);
        return await WithUnitOfWorkAsync(async () =>
            (await GetRequiredService<DuplicateDetector>().FindOriginalAsync(Phones[phone], Types[type], Models[model], now))?.Id);
    }

    [Fact]
    public async Task Finds_the_reference_original_and_spam_never_changes_the_result()
    {
        var gen =
            from history in SpecGen.ArrayOf().Select(a => a.Take(10).ToArray())
            from spam in SpecGen.Select(s => s with { Spam = true }).ArrayOf().Select(a => a.Take(4).ToArray())
            from phone in Gen.Choose(0, Phones.Length - 1)
            from type in Gen.Choose(0, Types.Length - 1)
            from model in Gen.Choose(0, Models.Length - 1)
            select (history, spam, phone, type, model);

        var now = T0.AddDays(10);
        foreach (var (history, spam, phone, type, model) in gen.Sample(Rounds, 10))
        {
            await WithDbAsync(db => db.Leads.ExecuteDeleteAsync());
            var stored = new List<(Spec Spec, Guid Id, DateTime CreatedAt)>();
            for (var i = 0; i < history.Length; i++)
            {
                var (id, at) = await InsertAsync(history[i], now, i + 1);
                stored.Add((history[i], id, at));
            }

            var candidates = stored
                .Where(s => !s.Spec.Spam && s.Spec.Phone == phone && s.Spec.Type == type && s.Spec.Model == model
                            && s.CreatedAt >= now - TimeSpan.FromHours(24))
                .ToList();
            var newest = candidates.Count == 0 ? (DateTime?)null : candidates.Max(c => c.CreatedAt);
            var acceptable = candidates.Where(c => c.CreatedAt == newest).Select(c => c.Id).ToHashSet();
            var why = $"lịch sử [{string.Join(", ", history.Select(h => h.ToString()))}], hỏi ({phone},{Types[type]},{model})";

            var found = await DetectAsync(phone, type, model, now);
            if (acceptable.Count == 0) found.ShouldBeNull(why);
            else acceptable.ShouldContain(found!.Value, why);

            for (var i = 0; i < spam.Length; i++)
            {
                await InsertAsync(spam[i], now, 100 + i);
            }
            var withSpam = await DetectAsync(phone, type, model, now);
            withSpam.ShouldBe(found, $"{why}; thêm Spam [{string.Join(", ", spam.Select(s => s.ToString()))}] làm đổi kết quả");
        }
    }
}
