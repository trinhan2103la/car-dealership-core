using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Shouldly;
using Xunit;

namespace CarDealership.CoreService.Analytics;

/// <summary>
/// Task 8.19 (Req 19.10): <see cref="AnalyticsRetentionService"/> trên PostgreSQL thật. Chỉ xóa <c>ana_events</c> cũ hơn
/// 90 ngày lịch giờ VN mà ngày nhận và ngày <c>client_at</c> đều có run Succeeded, theo lô 5.000 dòng; aggregate giữ nguyên.
/// </summary>
[Collection(CoreServiceTestConsts.CollectionDefinitionName)]
[Trait("Category", "Integration")]
public class AnalyticsRetentionTests : AnalyticsJobTestBase
{
    private AnalyticsRetentionService Retention => GetRequiredService<AnalyticsRetentionService>();

    private static DateTime At(DateOnly day, int hour = 5) => AnalyticsTime.StartOfDayUtc(day).AddHours(hour);

    private Task MarkRunAsync(DateOnly day, string status = AggregationRun.Succeeded) => WithDbAsync(db => db.Database.ExecuteSqlInterpolatedAsync(
        $"INSERT INTO ana_aggregation_runs (day, status, computed_at, error) VALUES ({day}, {status}, now(), NULL) ON CONFLICT (day) DO NOTHING"));

    private Task InsertManyAsync(DateTime atUtc, int count) => WithDbAsync(db => db.Database.ExecuteSqlInterpolatedAsync(
        $"""
        INSERT INTO ana_events (type, visitor_id, path, referrer_domain, device, client_at, received_at, is_demo)
        SELECT 'page_view', gen_random_uuid(), '/', '', 'desktop', {atUtc}, {atUtc}, false FROM generate_series(1, {count})
        """));

    private Task<int> EventCountAsync() => WithDbAsync(db => db.AnalyticsEvents.CountAsync());

    [Fact]
    public void Cutoff_keeps_today_and_the_89_days_before_it()
    {
        AnalyticsRetentionService.CutoffUtc(Today).ShouldBe(AnalyticsTime.StartOfDayUtc(Today.AddDays(-89)));
    }

    [Fact]
    public async Task An_event_91_days_old_with_a_Succeeded_run_is_deleted()
    {
        var day = Today.AddDays(-91);
        await MarkRunAsync(day);
        await AddEventsAsync(PageViewAt(Guid.NewGuid(), At(day)));

        var result = await Retention.RunAsync();

        result.Skipped.ShouldBeFalse();
        result.DeletedRows.ShouldBe(1);
        result.Batches.ShouldBe(1);
        (await EventCountAsync()).ShouldBe(0);
    }

    [Fact]
    public async Task An_event_91_days_old_without_a_Succeeded_run_is_kept_even_when_the_run_Failed()
    {
        var missing = Today.AddDays(-91);
        var failed = Today.AddDays(-92);
        await MarkRunAsync(failed, AggregationRun.Failed);
        await AddEventsAsync(PageViewAt(Guid.NewGuid(), At(missing)), PageViewAt(Guid.NewGuid(), At(failed)));

        var result = await Retention.RunAsync();

        result.DeletedRows.ShouldBe(0);
        (await EventCountAsync()).ShouldBe(2);
    }

    [Fact]
    public async Task Events_inside_the_90_calendar_days_are_kept_and_the_boundary_is_00_00_Vietnam_time()
    {
        var oldest = Today.AddDays(-89);
        var justOutside = Today.AddDays(-90);
        foreach (var day in new[] { Today.AddDays(-89), Today.AddDays(-30), Today, justOutside })
        {
            await MarkRunAsync(day);
        }

        await AddEventsAsync(
            PageViewAt(Guid.NewGuid(), At(Today.AddDays(-89), hour: 0)), // 00:00 VN của ngày cuối còn giữ → giữ
            PageViewAt(Guid.NewGuid(), At(oldest, hour: 12)),
            PageViewAt(Guid.NewGuid(), At(Today.AddDays(-30))),
            PageViewAt(Guid.NewGuid(), At(Today)),
            PageViewAt(Guid.NewGuid(), At(justOutside, hour: 23).AddMinutes(59))); // 23:59 VN của ngày thứ 91 → xóa

        var result = await Retention.RunAsync();

        result.DeletedRows.ShouldBe(1);
        (await EventCountAsync()).ShouldBe(4);
        (await WithDbAsync(db => db.AnalyticsEvents.AsNoTracking().AnyAsync(e => e.ClientAt == At(justOutside, 23).AddMinutes(59)))).ShouldBeFalse();
    }

    [Fact]
    public async Task An_old_event_whose_client_day_has_no_Succeeded_run_is_kept()
    {
        var received = Today.AddDays(-91);
        var client = Today.AddDays(-92);
        await MarkRunAsync(received);
        var skewed = PageViewAt(Guid.NewGuid(), At(client));
        skewed.ReceivedAt = At(received);
        await AddEventsAsync(skewed);

        (await Retention.RunAsync()).DeletedRows.ShouldBe(0);

        await MarkRunAsync(client);
        (await Retention.RunAsync()).DeletedRows.ShouldBe(1);
    }

    [Fact]
    public async Task Twelve_thousand_expired_rows_are_deleted_in_three_batches_and_aggregates_are_kept()
    {
        var day = Today.AddDays(-100);
        await MarkRunAsync(day);
        await InsertManyAsync(At(day), 12_000);
        await InsertManyAsync(At(Today), 3);
        await WithDbAsync(db => db.Database.ExecuteSqlInterpolatedAsync(
            $"INSERT INTO ana_daily_traffic (day, is_demo, visits, unique_visitors, page_views) VALUES ({day}, false, 5, 4, 12000)"));

        var result = await Retention.RunAsync();

        result.DeletedRows.ShouldBe(12_000);
        result.Batches.ShouldBe(3);
        (await EventCountAsync()).ShouldBe(3);
        (await TrafficAsync()).Single().PageViews.ShouldBe(12_000);
    }

    [Fact]
    public async Task Exactly_one_full_batch_of_rows_ends_with_a_second_empty_probe_and_reports_one_batch()
    {
        var day = Today.AddDays(-100);
        await MarkRunAsync(day);
        await InsertManyAsync(At(day), AnalyticsRetentionService.BatchSize);

        var result = await Retention.RunAsync();

        result.DeletedRows.ShouldBe(AnalyticsRetentionService.BatchSize);
        result.Batches.ShouldBe(1);
        (await EventCountAsync()).ShouldBe(0);
    }

    [Fact]
    public async Task A_run_is_skipped_while_another_connection_holds_the_retention_lock()
    {
        var day = Today.AddDays(-91);
        await MarkRunAsync(day);
        await AddEventsAsync(PageViewAt(Guid.NewGuid(), At(day)));
        AnalyticsRetentionResult skipped;
        await using (var holder = await OpenHolderAsync(AnalyticsJobLocks.Retention))
        {
            skipped = await Retention.RunAsync();
        }

        skipped.Skipped.ShouldBeTrue();
        (await EventCountAsync()).ShouldBe(1);
        (await Retention.RunAsync()).DeletedRows.ShouldBe(1);
    }

    [Fact]
    public async Task Retention_after_aggregation_never_removes_events_that_were_not_aggregated()
    {
        // Ngày 80 ngày trước được tổng hợp bởi job thật (nằm trong cửa sổ 90 ngày): event còn nguyên vì chưa hết hạn.
        var inside = Today.AddDays(-80);
        await AddEventsAsync(PageViewAt(Guid.NewGuid(), At(inside)));
        await Aggregation.RunAsync();

        (await Retention.RunAsync()).DeletedRows.ShouldBe(0);

        (await EventCountAsync()).ShouldBe(1);
        (await TrafficAsync()).Single(t => t.Day == inside).PageViews.ShouldBe(1);
    }
}
