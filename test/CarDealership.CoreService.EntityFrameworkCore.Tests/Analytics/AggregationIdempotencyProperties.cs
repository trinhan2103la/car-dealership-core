using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CarDealership.CoreService.Leads;
using FsCheck;
using FsCheck.Fluent;
using Microsoft.EntityFrameworkCore;
using Shouldly;
using Xunit;

namespace CarDealership.CoreService.Analytics;

/// <summary>
/// Property 27 (task 8.18, Req 19.6, 19.11): chạy aggregate cùng một ngày hai lần trên cùng dữ liệu cho CÙNG tập dòng
/// <c>ana_daily_*</c>, không trùng tổ hợp khóa chính, và tập dòng đó khớp hàm thuần <see cref="DayAggregator"/>. Event ngẫu
/// nhiên (nhiều visitor, hai CarModel, demo lẫn thật, quanh mốc 30 phút và nửa đêm, gồm ngày trước) cộng Lead cố định, chạy qua
/// <see cref="AnalyticsAggregationService"/> thật trên PostgreSQL. Dùng DB thật nên số vòng giảm còn 20 (Testing Strategy).
/// </summary>
[Collection(CoreServiceTestConsts.CollectionDefinitionName)]
[Trait("Category", "Integration")]
public class AggregationIdempotencyProperties : AnalyticsJobTestBase
{
    private const int Rounds = 20;

    private static readonly Guid[] Models = { Guid.Parse("aaaaaaaa-0000-0000-0000-000000000001"), Guid.Parse("aaaaaaaa-0000-0000-0000-000000000002") };

    private readonly record struct EventSpec(bool CarView, int Visitor, int Model, int Minute, bool Demo);

    // Mốc 15 phút từ 4 mốc trước 00:00 hôm qua (giờ VN) tới hết hôm nay, lệch -1/0/+1 phút để chạm đúng biên 30:00 và nửa đêm.
    private static readonly Gen<EventSpec> Spec =
        from carView in Gen.Elements(false, true, false)
        from visitor in Gen.Choose(0, 2)
        from model in Gen.Choose(0, 1)
        from slot in Gen.Choose(-4, 192)
        from jitter in Gen.Elements(-1, 0, 1)
        from demo in Gen.Elements(false, false, false, true)
        select new EventSpec(carView, visitor, model, (slot * 15) + jitter, demo);

    private static readonly Gen<EventSpec[]> Specs =
        from count in Gen.Choose(0, 14)
        from specs in Spec.ArrayOf(count)
        select specs;

    private static readonly Guid[] Visitors =
    {
        Guid.Parse("bbbbbbbb-0000-0000-0000-000000000001"),
        Guid.Parse("bbbbbbbb-0000-0000-0000-000000000002"),
        Guid.Parse("bbbbbbbb-0000-0000-0000-000000000003"),
    };

    private static AnalyticsEvent ToEvent(EventSpec s)
    {
        // minute = 0 là 00:00 hôm qua giờ VN; hôm nay bắt đầu ở phút 1440.
        var at = AnalyticsTime.StartOfDayUtc(Yesterday).AddMinutes(s.Minute);
        return new AnalyticsEvent
        {
            Type = s.CarView ? AnalyticsEvent.CarDetailView : AnalyticsEvent.PageView,
            VisitorId = Visitors[s.Visitor],
            Path = s.CarView ? "/xe/vios" : "/",
            CarModelId = s.CarView ? Models[s.Model] : null,
            ReferrerDomain = string.Empty,
            Device = "desktop",
            ClientAt = at,
            ReceivedAt = at,
            IsDemo = s.Demo,
        };
    }

    private async Task<List<string>> SnapshotAsync() => await WithDbAsync(async db =>
    {
        var rows = new List<string>();
        rows.AddRange((await db.DailyTraffic.AsNoTracking().ToListAsync()).Select(t => $"traffic|{t.Day}|{t.IsDemo}|{t.Visits}|{t.UniqueVisitors}|{t.PageViews}"));
        rows.AddRange((await db.DailyCarViews.AsNoTracking().ToListAsync()).Select(v => $"car|{v.Day}|{v.CarModelId}|{v.IsDemo}|{v.Views}|{v.UniqueViewers}"));
        rows.AddRange((await db.DailyLeads.AsNoTracking().ToListAsync()).Select(l => $"lead|{l.Day}|{l.LeadType}|{l.ShowroomId}|{l.CarModelId}|{l.IsDemo}|{l.Count}"));
        rows.AddRange((await db.DailyTestDrives.AsNoTracking().ToListAsync()).Select(d => $"drive|{d.Day}|{d.Status}|{d.ShowroomId}|{d.CarModelId}|{d.IsDemo}|{d.Count}"));
        rows.Sort(StringComparer.Ordinal);
        return rows;
    });

    private static IEnumerable<string> Expected(AggregationDayResult r) =>
        r.Traffic.Select(t => $"traffic|{t.Day}|{t.IsDemo}|{t.Visits}|{t.UniqueVisitors}|{t.PageViews}")
            .Concat(r.CarViews.Select(v => $"car|{v.Day}|{v.CarModelId}|{v.IsDemo}|{v.Views}|{v.UniqueViewers}"))
            .Concat(r.Leads.Select(l => $"lead|{l.Day}|{l.LeadType}|{l.ShowroomId}|{l.CarModelId}|{l.IsDemo}|{l.Count}"))
            .Concat(r.TestDrives.Select(d => $"drive|{d.Day}|{d.Status}|{d.ShowroomId}|{d.CarModelId}|{d.IsDemo}|{d.Count}"));

    [Fact]
    public async Task Aggregating_the_same_day_twice_gives_the_same_rows_and_no_duplicate_keys()
    {
        // Lead cố định (không bị xóa giữa các vòng): một tư vấn và một lịch lái thử, cùng ngày hôm nay.
        var showroom = await CreateShowroomAsync();
        var model = await CreatePublishedModelAsync();
        await SubmitAsync(Consultation());
        await SubmitAsync(TestDrive(model, showroom, T0.AddDays(2)));

        var rounds = 0;
        // FsCheck 3: Sample(số mẫu, kích thước).
        foreach (var specs in Specs.Sample(Rounds, 14))
        {
            rounds++;
            await WithDbAsync(db => db.Database.ExecuteSqlRawAsync(
                "TRUNCATE ana_events, ana_daily_traffic, ana_daily_car_views, ana_daily_leads, ana_daily_test_drives, ana_aggregation_runs"));
            await AddEventsAsync(specs.Select(ToEvent).ToArray());

            var first = await Aggregation.RunAsync();
            var afterFirst = await SnapshotAsync();
            var second = await Aggregation.RunAsync();
            var afterSecond = await SnapshotAsync();

            first.FailedDays.ShouldBeEmpty($"vòng {rounds}");
            second.FailedDays.ShouldBeEmpty($"vòng {rounds}");
            afterSecond.ShouldBe(afterFirst, $"vòng {rounds}: chạy lần hai đổi dữ liệu");
            afterSecond.Distinct().Count().ShouldBe(afterSecond.Count, $"vòng {rounds}: có dòng trùng");

            // Khớp hàm thuần cho ba ngày có dữ liệu (các ngày còn lại không có event, Lead chỉ ở hôm nay).
            var expected = new List<string>();
            foreach (var day in new[] { Yesterday.AddDays(-1), Yesterday, Today })
            {
                var events = await WithDbAsync(db => db.AnalyticsEvents.AsNoTracking()
                    .Where(e => e.ClientAt >= AnalyticsTime.StartOfDayUtc(day.AddDays(-1)) && e.ClientAt < AnalyticsTime.StartOfDayUtc(day.AddDays(1)))
                    .ToListAsync());
                var leads = day == Today
                    ? (await AllLeadsAsync()).Select(l => new LeadFact(
                        l.Type.ToString(), l.Status.ToString(), l.IsDemo, l.ShowroomId, l.CarModelId, DateTime.SpecifyKind(l.CreationTime, DateTimeKind.Utc))).ToList()
                    : new List<LeadFact>();
                expected.AddRange(Expected(DayAggregator.Compute(new AggregationDayInputs(events, leads), day)));
            }

            expected.Sort(StringComparer.Ordinal);
            afterSecond.ShouldBe(expected, $"vòng {rounds}: khác hàm thuần");

            var runs = await RunsAsync();
            runs.Values.ShouldAllBe(r => r.Status == AggregationRun.Succeeded);
        }

        rounds.ShouldBe(Rounds);
    }
}
