using System;
using System.Linq;
using System.Threading.Tasks;
using CarDealership.CoreService.Leads;
using Shouldly;
using Xunit;

namespace CarDealership.CoreService.Analytics;

/// <summary>
/// Task 8.21 (Req 19.8, 19.9, 20.1, 20.4) và 8.26: <c>GET /api/analytics/dashboard</c> trên PostgreSQL thật, với seed nhỏ có kết quả
/// tính tay. Hôm nay = 2026-12-01 (thứ Ba). Khoảng chính: 2026-11-23 (thứ Hai) đến 2026-12-01.
/// <code>
/// ngày   visits unique pv | xe A  xe B  xe C | Lead (loại, showroom)           | Test_Drive (trạng thái, showroom)
/// 11-23    10     8    25 |  5                | Consultation (không showroom) x2 |
/// 11-24     4     4     6 |       15          | TestDrive S1 x3                  | Registered S1 x1, Confirmed S1 x2
/// 11-30    20    15    50 |  7                | ShowroomContact S2 x1, Consultation S1 x4 |
/// 12-01     6     5     9 |  3         20     | TestDrive S2 x2                  | Completed S2 x1, Cancelled S2 x1
/// tổng     40          90 | 15    15   20     | 12 Lead (6 / 5 / 1)              | 5
/// </code>
/// Raw page_view (client_at): 11-23 {v1, v2}, 11-24 {v1, v3}, 11-30 {v2, v4}, 12-01 {v4, v5}.
/// </summary>
[Collection(CoreServiceTestConsts.CollectionDefinitionName)]
[Trait("Category", "Integration")]
public class DashboardQueryTests : DashboardTestBase
{
    private Guid _s1, _s2, _a, _b, _c;
    private static readonly DateTime RunTime = new(2026, 12, 1, 3, 4, 56, DateTimeKind.Utc);

    private async Task SeedMainAsync()
    {
        _s1 = await CreateShowroomAsync("Showroom S1");
        _s2 = await CreateShowroomAsync("Showroom S2");
        _a = await CreatePublishedModelAsync("aaa");
        _b = await CreatePublishedModelAsync("bbb");
        _c = await CreatePublishedModelAsync("ccc");
        var d = await CreatePublishedModelAsync("ddd");
        await SeedAsync(
            traffic: new[] { Traffic(D(11, 23), 10, 8, 25), Traffic(D(11, 24), 4, 4, 6), Traffic(D(11, 30), 20, 15, 50), Traffic(D(12, 1), 6, 5, 9) },
            carViews: new[]
            {
                Views(D(11, 23), _a, 5), Views(D(11, 30), _a, 7), Views(D(12, 1), _a, 3),
                Views(D(11, 24), _b, 15), Views(D(12, 1), _c, 20), Views(D(12, 1), d, 0),
            },
            leads: new[]
            {
                Leads(D(11, 23), LeadType.Consultation, null, null, 2),
                Leads(D(11, 24), LeadType.TestDrive, _s1, _a, 3),
                Leads(D(11, 30), LeadType.ShowroomContact, _s2, null, 1),
                Leads(D(11, 30), LeadType.Consultation, _s1, null, 4),
                Leads(D(12, 1), LeadType.TestDrive, _s2, _c, 2),
            },
            testDrives: new[]
            {
                TestDrives(D(11, 24), LeadStatus.Registered, _s1, _a, 1),
                TestDrives(D(11, 24), LeadStatus.Confirmed, _s1, _a, 2),
                TestDrives(D(12, 1), LeadStatus.Completed, _s2, _c, 1),
                TestDrives(D(12, 1), LeadStatus.Cancelled, _s2, _c, 1),
            },
            runs: new[]
            {
                Run(D(11, 23), RunTime.AddHours(-20)), Run(D(11, 30), RunTime.AddHours(-3)), Run(D(12, 1), RunTime), Run(D(12, 2), RunTime.AddDays(1)),
            });
        var (v1, v2, v3, v4, v5) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        DateTime At(int month, int day) => AnalyticsTime.StartOfDayUtc(D(month, day)).AddHours(3);
        await AddEventsAsync(
            PageViewAt(v1, At(11, 23)), PageViewAt(v2, At(11, 23)),
            PageViewAt(v1, At(11, 24)), PageViewAt(v3, At(11, 24)),
            PageViewAt(v2, At(11, 30)), PageViewAt(v4, At(11, 30)),
            PageViewAt(v4, At(12, 1)), PageViewAt(v4, At(12, 1).AddHours(1)), PageViewAt(v5, At(12, 1)),
            // Không tính: ngoài khoảng, không phải page_view.
            PageViewAt(Guid.NewGuid(), At(11, 22)),
            new AnalyticsEvent
            {
                Type = AnalyticsEvent.CarDetailView, VisitorId = Guid.NewGuid(), Path = "/cars/x", CarModelId = _a, ReferrerDomain = string.Empty,
                Device = "desktop", ClientAt = At(12, 1), ReceivedAt = At(12, 1),
            });
    }

    // ---------- khoảng và độ chi tiết ----------

    [Fact]
    public async Task Daily_series_matches_the_hand_computed_sums_and_totals()
    {
        await SeedMainAsync();
        var r = await AsAdminDashboardAsync(Range(D(11, 23), D(12, 1)));

        r.Series.Count.ShouldBe(9);
        r.Series.Select(s => s.Visits).ShouldBe(new long[] { 10, 4, 0, 0, 0, 0, 0, 20, 6 });
        r.Series.Select(s => s.UniqueVisitors.Value).ShouldBe(new long?[] { 8, 4, 0, 0, 0, 0, 0, 15, 5 });
        r.Series.ShouldAllBe(s => s.UniqueVisitors.Available);

        r.Totals.Visits.ShouldBe(40);
        r.Totals.PageViews.ShouldBe(90);
        r.Totals.CarDetailViews.ShouldBe(50);
        r.Totals.Leads.Consultation.ShouldBe(6);
        r.Totals.Leads.TestDrive.ShouldBe(5);
        r.Totals.Leads.ShowroomContact.ShouldBe(1);
        r.Totals.Leads.Total.ShouldBe(12);
        (r.Totals.TestDrives.Registered, r.Totals.TestDrives.Confirmed, r.Totals.TestDrives.Completed, r.Totals.TestDrives.Cancelled)
            .ShouldBe((1, 2, 1, 1));
        r.ConversionRate.Value.ShouldBe(30.00m);
        r.ConversionRate.Label.ShouldBeNull();
        r.From.ShouldBe(D(11, 23));
        r.To.ShouldBe(D(12, 1));
        r.ScopeRestricted.ShouldBeFalse();
    }

    [Fact]
    public async Task Weekly_series_sums_days_monday_to_sunday_and_recomputes_unique_from_raw()
    {
        await SeedMainAsync();
        var r = await AsAdminDashboardAsync(Range(D(11, 23), D(12, 1), DashboardGranularity.Week));

        r.Series.Select(s => (s.Start, s.End)).ShouldBe(new[] { (D(11, 23), D(11, 29)), (D(11, 30), D(12, 1)) });
        r.Series.Select(s => s.Visits).ShouldBe(new long[] { 14, 26 });
        r.Series.Select(s => s.PageViews).ShouldBe(new long[] { 31, 59 });
        r.Series.Select(s => s.CarDetailViews).ShouldBe(new long[] { 20, 30 });
        r.Series.Select(s => s.Leads.Total).ShouldBe(new long[] { 5, 7 });
        // Unique tuần: COUNT(DISTINCT) raw, KHÔNG phải tổng unique ngày (8+4=12 và 15+5=20).
        r.Series.Select(s => s.UniqueVisitors.Value).ShouldBe(new long?[] { 3, 3 });
        r.Series.ShouldAllBe(s => s.UniqueVisitors.Available);
        r.Totals.UniqueVisitors.Value.ShouldBe(5);
    }

    [Fact]
    public async Task Monthly_series_splits_at_the_month_boundary()
    {
        await SeedMainAsync();
        var r = await AsAdminDashboardAsync(Range(D(11, 23), D(12, 1), DashboardGranularity.Month));

        r.Series.Select(s => (s.Start, s.End, s.Visits)).ShouldBe(new[] { (D(11, 23), D(11, 30), 34L), (D(12, 1), D(12, 1), 6L) });
        r.Series.Select(s => s.UniqueVisitors.Value).ShouldBe(new long?[] { 4, 2 });
    }

    [Fact]
    public async Task Period_touching_a_day_without_raw_has_null_unique_and_other_metrics_stay()
    {
        // Hôm nay 2026-12-01: raw còn từ 2026-09-03 (hôm nay - 89). Tuần 31/08-06/09 chạm 31/08, 01/09, 02/09 đã mất raw.
        var model = await CreatePublishedModelAsync("aaa");
        await SeedAsync(
            traffic: new[] { Traffic(D(8, 31), 3, 3, 4), Traffic(D(9, 8), 5, 4, 6) },
            carViews: new[] { Views(D(9, 8), model, 2) });
        await AddEventsAsync(PageViewAt(Guid.NewGuid(), AnalyticsTime.StartOfDayUtc(D(9, 8)).AddHours(3)));

        var r = await AsAdminDashboardAsync(Range(D(8, 31), D(9, 13), DashboardGranularity.Week));

        r.Series.Count.ShouldBe(2);
        r.Series[0].UniqueVisitors.Available.ShouldBeFalse();
        r.Series[0].UniqueVisitors.Value.ShouldBeNull();
        r.Series[0].Visits.ShouldBe(3);
        r.Series[1].UniqueVisitors.Available.ShouldBeTrue();
        r.Series[1].UniqueVisitors.Value.ShouldBe(1);
        r.Totals.UniqueVisitors.Available.ShouldBeFalse();
        r.Totals.UniqueVisitors.Value.ShouldBeNull();
        r.Totals.Visits.ShouldBe(8);
        r.Totals.CarDetailViews.ShouldBe(2);

        // Cùng khoảng nhưng độ chi tiết ngày: Unique từng ngày lấy từ aggregate nên vẫn khả dụng.
        var daily = await AsAdminDashboardAsync(Range(D(8, 31), D(9, 13)));
        daily.Series.ShouldAllBe(s => s.UniqueVisitors.Available);
        daily.Series[0].UniqueVisitors.Value.ShouldBe(3);
    }

    [Fact]
    public async Task First_day_with_raw_is_available_and_the_day_before_is_not()
    {
        await AddEventsAsync(PageViewAt(Guid.NewGuid(), AnalyticsTime.StartOfDayUtc(D(9, 3)).AddHours(3)));
        var kept = await AsAdminDashboardAsync(Range(D(9, 3), D(9, 3), DashboardGranularity.Week));
        kept.Totals.UniqueVisitors.Available.ShouldBeTrue();
        kept.Totals.UniqueVisitors.Value.ShouldBe(1);
        var lost = await AsAdminDashboardAsync(Range(D(9, 2), D(9, 3), DashboardGranularity.Week));
        lost.Totals.UniqueVisitors.Available.ShouldBeFalse();
    }

    [Fact]
    public async Task Top_car_models_skip_zero_views_and_break_ties_by_slug()
    {
        await SeedMainAsync();
        var r = await AsAdminDashboardAsync(Range(D(11, 23), D(12, 1)));

        // C = 20; A = 15 và B = 15 hòa nhau nên "aaa-…" đứng trước "bbb-…"; D chỉ có dòng 0 lượt xem nên bị bỏ.
        r.TopCarModels.Select(m => m.CarModelId).ShouldBe(new[] { _c, _a, _b });
        r.TopCarModels.Select(m => m.Views).ShouldBe(new long[] { 20, 15, 15 });
        r.TopCarModels[0].Slug.ShouldStartWith("ccc-");
        r.TopCarModels[0].Name.ShouldStartWith("ccc ");
    }

    [Fact]
    public async Task Top_car_models_are_limited_to_ten()
    {
        var views = new System.Collections.Generic.List<DailyCarViews>();
        var ids = new System.Collections.Generic.List<Guid>();
        for (var i = 1; i <= 11; i++)
        {
            var id = await CreatePublishedModelAsync($"m{i:00}");
            ids.Add(id);
            views.Add(Views(D(12, 1), id, 1));
        }
        await SeedAsync(carViews: views.ToArray());

        var r = await AsAdminDashboardAsync(Range(D(12, 1), D(12, 1)));

        r.TopCarModels.Count.ShouldBe(10);
        r.TopCarModels.Select(m => m.CarModelId).ShouldBe(ids.Take(10));
    }

    [Fact]
    public async Task CarModel_filter_limits_views_leads_and_test_drives_but_not_traffic()
    {
        await SeedMainAsync();
        var r = await AsAdminDashboardAsync(Range(D(11, 23), D(12, 1), model: _a));

        r.Totals.Visits.ShouldBe(40);
        r.Totals.CarDetailViews.ShouldBe(15);
        r.Totals.Leads.TestDrive.ShouldBe(3);
        r.Totals.Leads.Total.ShouldBe(3);
        (r.Totals.TestDrives.Registered, r.Totals.TestDrives.Confirmed, r.Totals.TestDrives.Completed).ShouldBe((1, 2, 0));
        r.TopCarModels.Select(m => m.CarModelId).ShouldBe(new[] { _a });
    }

    // ---------- khoảng sai và mặc định ----------

    [Fact]
    public async Task Range_of_366_days_and_of_one_day_are_accepted()
    {
        (await AsAdminDashboardAsync(Range(D(12, 1).AddDays(-365), D(12, 1)))).Series.Count.ShouldBe(366);
        (await AsAdminDashboardAsync(Range(D(12, 1), D(12, 1)))).Series.Count.ShouldBe(1);
    }

    [Fact]
    public async Task Range_longer_than_366_days_or_reversed_is_a_400_validation_error()
    {
        (await ValidationMembersAsync(() => AsAdminDashboardAsync(Range(D(12, 1).AddDays(-366), D(12, 1)))))
            .ShouldContain("to");
        (await ValidationMembersAsync(() => AsAdminDashboardAsync(Range(D(12, 2), D(12, 1)))))
            .ShouldContain("from");
        (await ValidationMembersAsync(() => AsAdminDashboardAsync(Range(D(12, 1), D(12, 1), (DashboardGranularity)7))))
            .ShouldContain("granularity");
    }

    [Fact]
    public async Task Missing_range_defaults_to_the_last_30_days_ending_today()
    {
        var r = await AsAdminDashboardAsync(new DashboardInput());
        r.To.ShouldBe(D(12, 1));
        r.From.ShouldBe(D(11, 2));
        r.Series.Count.ShouldBe(30);
        r.Granularity.ShouldBe(DashboardGranularity.Day);
    }

    [Fact]
    public void ResolveRange_uses_today_as_the_default_end()
    {
        var (from, to) = AnalyticsDashboardAppService.ResolveRange(new DashboardInput { From = D(11, 20) }, D(12, 1));
        (from, to).ShouldBe((D(11, 20), D(12, 1)));
    }
}
