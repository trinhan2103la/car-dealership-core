using System;
using System.Linq;
using System.Threading.Tasks;
using CarDealership.CoreService.Leads;
using Microsoft.Extensions.Options;
using Volo.Abp.Validation;
using Shouldly;

namespace CarDealership.CoreService.Analytics;

/// <summary>
/// Nền chung cho test dashboard (8.21, 8.22, 8.26): seed nhỏ có kết quả tính tay (xem <see cref="DashboardQueryTests"/>), gọi
/// dashboard như Admin_User, bật/tắt chế độ demo.
/// </summary>
public abstract class DashboardTestBase : AnalyticsJobTestBase
{
    protected IAnalyticsDashboardAppService Dashboard => GetRequiredService<IAnalyticsDashboardAppService>();

    protected static DateOnly D(int month, int day) => new(2026, month, day);

    protected static DashboardInput Range(DateOnly from, DateOnly to, DashboardGranularity g = DashboardGranularity.Day,
        Guid? showroom = null, Guid? model = null) =>
        new() { From = from, To = to, Granularity = g, ShowroomId = showroom, CarModelId = model };

    protected Task<DashboardDto> AsAdminDashboardAsync(DashboardInput input) => AsAdminAsync(() => Dashboard.GetAsync(input));

    protected void SetDemoMode(bool demo) => GetRequiredService<IOptions<AnalyticsOptions>>().Value.EventsAreDemo = demo;

    protected Task SeedAsync(
        DailyTraffic[]? traffic = null, DailyCarViews[]? carViews = null, DailyLeads[]? leads = null, DailyTestDrives[]? testDrives = null,
        params AggregationRun[] runs) => WithDbAsync(async db =>
    {
        db.DailyTraffic.AddRange(traffic ?? Array.Empty<DailyTraffic>());
        db.DailyCarViews.AddRange(carViews ?? Array.Empty<DailyCarViews>());
        db.DailyLeads.AddRange(leads ?? Array.Empty<DailyLeads>());
        db.DailyTestDrives.AddRange(testDrives ?? Array.Empty<DailyTestDrives>());
        db.AggregationRuns.AddRange(runs);
        await db.SaveChangesAsync();
        return 0;
    });

    protected static DailyTraffic Traffic(DateOnly day, int visits, int unique, int pageViews, bool demo = false) =>
        new() { Day = day, Visits = visits, UniqueVisitors = unique, PageViews = pageViews, IsDemo = demo };

    protected static DailyCarViews Views(DateOnly day, Guid model, int views, bool demo = false) =>
        new() { Day = day, CarModelId = model, Views = views, UniqueViewers = views, IsDemo = demo };

    protected static DailyLeads Leads(DateOnly day, LeadType type, Guid? showroom, Guid? model, int count, bool demo = false) =>
        new()
        {
            Day = day, LeadType = type.ToString(), ShowroomId = showroom ?? AnalyticsAggregateKeys.None,
            CarModelId = model ?? AnalyticsAggregateKeys.None, Count = count, IsDemo = demo,
        };

    protected static DailyTestDrives TestDrives(DateOnly day, LeadStatus status, Guid showroom, Guid? model, int count, bool demo = false) =>
        new()
        {
            Day = day, Status = status.ToString(), ShowroomId = showroom, CarModelId = model ?? AnalyticsAggregateKeys.None,
            Count = count, IsDemo = demo,
        };

    protected static AggregationRun Run(DateOnly day, DateTime computedAtUtc) =>
        new() { Day = day, Status = AggregationRun.Succeeded, ComputedAt = computedAtUtc };

    protected static async Task<string[]> ValidationMembersAsync(Func<Task> action)
    {
        var ex = await Should.ThrowAsync<AbpValidationException>(action);
        return ex.ValidationErrors.SelectMany(e => e.MemberNames).ToArray();
    }
}
