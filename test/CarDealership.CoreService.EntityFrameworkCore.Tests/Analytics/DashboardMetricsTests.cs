using System;
using System.Linq;
using System.Threading.Tasks;
using CarDealership.CoreService.Identity;
using CarDealership.CoreService.Leads;
using Shouldly;
using Xunit;

namespace CarDealership.CoreService.Analytics;

/// <summary>
/// Task 8.22 (Req 20.5-20.11, 20.9): Conversion_Rate, Showroom_Scope, nhãn "Không hỗ trợ trong MVP" và "Dữ liệu demo", thời điểm
/// cập nhật đến phút, loại Demo_Data ngoài môi trường demo. Hôm nay = 2026-12-01.
/// </summary>
[Collection(CoreServiceTestConsts.CollectionDefinitionName)]
[Trait("Category", "Integration")]
public class DashboardMetricsTests : DashboardTestBase
{
    private static readonly DateTime RunTime = new(2026, 12, 1, 3, 4, 56, DateTimeKind.Utc);

    /// <summary>Visit 40; Lead: S1 {Consultation 4, TestDrive 3}, S2 {ShowroomContact 1, TestDrive 2}, không showroom {Consultation 2}.</summary>
    private async Task<(Guid S1, Guid S2)> SeedScopedAsync()
    {
        var s1 = await CreateShowroomAsync("Showroom S1");
        var s2 = await CreateShowroomAsync("Showroom S2");
        await SeedAsync(
            traffic: new[] { Traffic(D(11, 30), 30, 20, 60), Traffic(D(12, 1), 10, 8, 12) },
            leads: new[]
            {
                Leads(D(11, 30), LeadType.Consultation, s1, null, 4),
                Leads(D(11, 30), LeadType.ShowroomContact, s2, null, 1),
                Leads(D(12, 1), LeadType.TestDrive, s1, null, 3),
                Leads(D(12, 1), LeadType.TestDrive, s2, null, 2),
                Leads(D(12, 1), LeadType.Consultation, null, null, 2),
            },
            testDrives: new[]
            {
                TestDrives(D(12, 1), LeadStatus.Registered, s1, null, 3),
                TestDrives(D(12, 1), LeadStatus.Confirmed, s2, null, 2),
            });
        return (s1, s2);
    }

    // ---------- Conversion_Rate ----------

    [Fact]
    public async Task Conversion_rate_is_leads_over_visits_rounded_to_two_decimals()
    {
        // 1 Lead / 3 Visit = 33.333...% -> 33.33
        await SeedAsync(
            traffic: new[] { Traffic(D(12, 1), 3, 3, 3) },
            leads: new[] { Leads(D(12, 1), LeadType.Consultation, null, null, 1) });
        var r = await AsAdminDashboardAsync(Range(D(12, 1), D(12, 1)));
        r.ConversionRate.Value.ShouldBe(33.33m);
        r.ConversionRate.Label.ShouldBeNull();
    }

    [Fact]
    public async Task Conversion_rate_rounds_the_half_boundary_away_from_zero()
    {
        // 1 Lead / 20.000 Visit = 0.005% đúng biên -> 0.01 (banker's rounding sẽ cho 0.00).
        await SeedAsync(
            traffic: new[] { Traffic(D(12, 1), 20_000, 15_000, 40_000) },
            leads: new[] { Leads(D(12, 1), LeadType.Consultation, null, null, 1) });
        (await AsAdminDashboardAsync(Range(D(12, 1), D(12, 1)))).ConversionRate.Value.ShouldBe(0.01m);
    }

    [Fact]
    public async Task Conversion_rate_is_undefined_when_there_are_no_visits_even_if_there_are_leads()
    {
        await SeedAsync(leads: new[] { Leads(D(12, 1), LeadType.Consultation, null, null, 5) });
        var r = await AsAdminDashboardAsync(Range(D(12, 1), D(12, 1)));
        r.Totals.Visits.ShouldBe(0);
        r.ConversionRate.Value.ShouldBeNull();
        r.ConversionRate.Label.ShouldBe("Không xác định");
    }

    [Fact]
    public async Task Conversion_rate_with_visits_and_no_leads_is_zero_not_undefined()
    {
        await SeedAsync(traffic: new[] { Traffic(D(12, 1), 10, 8, 12) });
        var r = await AsAdminDashboardAsync(Range(D(12, 1), D(12, 1)));
        r.ConversionRate.Value.ShouldBe(0.00m);
        r.ConversionRate.Label.ShouldBeNull();
    }

    // ---------- Showroom_Scope ----------

    [Fact]
    public async Task User_without_scope_sees_everything_and_can_filter_by_showroom()
    {
        var (s1, _) = await SeedScopedAsync();
        var all = await AsAdminDashboardAsync(Range(D(11, 30), D(12, 1)));
        all.Totals.Leads.Total.ShouldBe(12);
        all.ConversionRate.Value.ShouldBe(30.00m); // 12 / 40
        all.ScopeRestricted.ShouldBeFalse();

        var filtered = await AsAdminDashboardAsync(Range(D(11, 30), D(12, 1), showroom: s1));
        (filtered.Totals.Leads.Consultation, filtered.Totals.Leads.TestDrive, filtered.Totals.Leads.ShowroomContact).ShouldBe((4, 3, 0));
        filtered.Totals.TestDrives.Registered.ShouldBe(3);
        filtered.Totals.TestDrives.Confirmed.ShouldBe(0);
        filtered.Totals.Visits.ShouldBe(40); // traffic không có chiều Showroom
        filtered.ConversionRate.Value.ShouldBe(17.50m); // 7 / 40
    }

    [Fact]
    public async Task Scoped_user_counts_only_own_showrooms_plus_leads_without_a_showroom()
    {
        var (s1, _) = await SeedScopedAsync();
        var staff = await CreateScopedStaffAsync(s1);

        var r = await AsUserAsync(staff, () => Dashboard.GetAsync(Range(D(11, 30), D(12, 1))));

        r.ScopeRestricted.ShouldBeTrue();
        // S1: Consultation 4 + TestDrive 3; không showroom: Consultation 2; S2 bị loại.
        (r.Totals.Leads.Consultation, r.Totals.Leads.TestDrive, r.Totals.Leads.ShowroomContact).ShouldBe((6, 3, 0));
        r.Totals.Leads.Total.ShouldBe(9);
        (r.Totals.TestDrives.Registered, r.Totals.TestDrives.Confirmed).ShouldBe((3, 0));
        r.Totals.Visits.ShouldBe(40);
        r.ConversionRate.Value.ShouldBe(22.50m); // 9 / 40
        r.Series.Sum(s => s.Leads.Total).ShouldBe(9);
    }

    [Fact]
    public async Task Scoped_user_with_an_empty_scope_sees_zero_leads_and_test_drives_and_zero_rate()
    {
        await SeedScopedAsync();
        var noScope = await CreateUserAsync(AppRoles.SalesStaff); // SalesStaff nhưng chưa có showroom nào

        var r = await AsUserAsync(noScope, () => Dashboard.GetAsync(Range(D(11, 30), D(12, 1))));

        r.ScopeRestricted.ShouldBeTrue();
        r.Totals.Leads.Total.ShouldBe(0);
        (r.Totals.TestDrives.Registered, r.Totals.TestDrives.Confirmed, r.Totals.TestDrives.Completed, r.Totals.TestDrives.Cancelled)
            .ShouldBe((0, 0, 0, 0));
        r.Totals.Visits.ShouldBe(40);
        r.ConversionRate.Value.ShouldBe(0.00m); // tử số 0 nhưng mẫu số khác 0: 0%, không phải "Không xác định"
    }

    [Fact]
    public async Task Scoped_user_cannot_filter_by_a_showroom_outside_the_scope()
    {
        var (s1, s2) = await SeedScopedAsync();
        var staff = await CreateScopedStaffAsync(s1);

        (await ValidationMembersAsync(() => AsUserAsync(staff, () => Dashboard.GetAsync(Range(D(11, 30), D(12, 1), showroom: s2)))))
            .ShouldContain("showroomId");
        var own = await AsUserAsync(staff, () => Dashboard.GetAsync(Range(D(11, 30), D(12, 1), showroom: s1)));
        own.Totals.Leads.Total.ShouldBe(7);
    }

    [Fact]
    public async Task User_who_is_not_SalesStaff_and_has_no_scope_is_not_restricted()
    {
        await SeedScopedAsync();
        var viewer = await CreateUserAsync(AppRoles.Viewer);
        var r = await AsUserAsync(viewer, () => Dashboard.GetAsync(Range(D(11, 30), D(12, 1))));
        r.ScopeRestricted.ShouldBeFalse();
        r.Totals.Leads.Total.ShouldBe(12);
    }

    // ---------- bán hàng, nhãn demo, thời điểm cập nhật ----------

    [Fact]
    public async Task Sales_metrics_are_not_supported_and_carry_no_numbers()
    {
        var r = await AsAdminDashboardAsync(Range(D(12, 1), D(12, 1)));
        foreach (var metric in new[] { r.Sales.Revenue, r.Sales.VehiclesSold, r.Sales.SalesOrders })
        {
            metric.NotSupported.ShouldBeTrue();
            metric.Label.ShouldBe("Không hỗ trợ trong MVP");
        }
        typeof(UnsupportedMetricDto).GetProperties().Select(p => p.PropertyType)
            .ShouldNotContain(t => t == typeof(decimal) || t == typeof(long) || t == typeof(int) || t == typeof(double));
    }

    [Fact]
    public async Task Last_updated_is_the_newest_succeeded_run_in_the_range_truncated_to_the_minute()
    {
        await SeedAsync(runs: new[]
        {
            Run(D(11, 30), RunTime.AddHours(-3)),
            Run(D(12, 1), RunTime),
            Run(D(12, 2), RunTime.AddDays(1)), // ngoài khoảng
            new AggregationRun { Day = D(11, 29), Status = AggregationRun.Failed, ComputedAt = RunTime.AddDays(-5) },
        });

        var r = await AsAdminDashboardAsync(Range(D(11, 29), D(12, 1)));
        r.LastUpdatedAt.ShouldBe(new DateTime(2026, 12, 1, 3, 4, 0, DateTimeKind.Utc));

        var none = await AsAdminDashboardAsync(Range(D(10, 1), D(10, 5)));
        none.LastUpdatedAt.ShouldBeNull();
    }

    [Fact]
    public async Task Demo_data_is_excluded_outside_the_demo_environment()
    {
        await SeedAsync(
            traffic: new[] { Traffic(D(12, 1), 10, 8, 12), Traffic(D(12, 1), 100, 90, 120, demo: true) },
            leads: new[] { Leads(D(12, 1), LeadType.Consultation, null, null, 2), Leads(D(12, 1), LeadType.Consultation, null, null, 7, demo: true) });
        SetDemoMode(false);

        var r = await AsAdminDashboardAsync(Range(D(12, 1), D(12, 1)));

        r.Totals.Visits.ShouldBe(10);
        r.Totals.Leads.Total.ShouldBe(2);
        r.ContainsDemoData.ShouldBeFalse();
        r.DemoData.Visits.ShouldBeFalse();
        r.DemoData.Leads.ShouldBeFalse();
    }

    [Fact]
    public async Task Demo_data_is_included_and_flagged_per_card_in_the_demo_environment()
    {
        var model = await CreatePublishedModelAsync("aaa");
        await SeedAsync(
            traffic: new[] { Traffic(D(12, 1), 10, 8, 12), Traffic(D(12, 1), 100, 90, 120, demo: true) },
            carViews: new[] { Views(D(12, 1), model, 4) },
            leads: new[] { Leads(D(12, 1), LeadType.Consultation, null, null, 2), Leads(D(12, 1), LeadType.Consultation, null, null, 7, demo: true) });
        SetDemoMode(true);

        var r = await AsAdminDashboardAsync(Range(D(12, 1), D(12, 1)));

        r.Totals.Visits.ShouldBe(110);
        r.Totals.Leads.Total.ShouldBe(9);
        r.ContainsDemoData.ShouldBeTrue();
        r.DemoData.Visits.ShouldBeTrue();
        r.DemoData.PageViews.ShouldBeTrue();
        r.DemoData.Leads.ShouldBeTrue();
        r.DemoData.ConversionRate.ShouldBeTrue();
        // Không có Demo_Data trong lượt xem xe và Test_Drive nên các thẻ đó không gắn nhãn.
        r.DemoData.CarDetailViews.ShouldBeFalse();
        r.DemoData.TopCarModels.ShouldBeFalse();
        r.DemoData.TestDrives.ShouldBeFalse();
        r.TopCarModels.Single().ContainsDemoData.ShouldBeFalse();
    }
}
