using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CarDealership.CoreService.EntityFrameworkCore;
using CarDealership.CoreService.Leads;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Shouldly;
using Xunit;

namespace CarDealership.CoreService.Analytics;

/// <summary>
/// Task 8.16 (Req 19.1, 19.6, 19.11, 19.12): <see cref="AnalyticsAggregationService"/> trên PostgreSQL thật. Khóa advisory,
/// ghi nguyên ngày trong một transaction (lỗi giả bằng trigger PostgreSQL ở ngày thứ hai), run log và tính bù.
/// </summary>
[Collection(CoreServiceTestConsts.CollectionDefinitionName)]
[Trait("Category", "Integration")]
public class AnalyticsAggregationTests : LeadTestBase
{
    // T0 = 2026-12-01 10:00 giờ VN. Hôm nay = 01/12, hôm qua = 30/11.
    protected static readonly DateOnly Today = new(2026, 12, 1);
    protected static readonly DateOnly Yesterday = new(2026, 11, 30);

    protected AnalyticsAggregationService Aggregation => GetRequiredService<AnalyticsAggregationService>();

    protected static AnalyticsEvent PageViewAt(Guid visitor, DateTime clientUtc, bool demo = false) => new()
    {
        Type = AnalyticsEvent.PageView, VisitorId = visitor, Path = "/", ReferrerDomain = string.Empty, Device = "desktop",
        ClientAt = clientUtc, ReceivedAt = clientUtc, IsDemo = demo,
    };

    protected Task AddEventsAsync(params AnalyticsEvent[] events) => WithDbAsync(async db =>
    {
        db.AnalyticsEvents.AddRange(events);
        await db.SaveChangesAsync();
        return 0;
    });

    protected Task<List<DailyTraffic>> TrafficAsync() =>
        WithDbAsync(db => db.DailyTraffic.AsNoTracking().OrderBy(t => t.Day).ThenBy(t => t.IsDemo).ToListAsync());

    protected Task<Dictionary<DateOnly, AggregationRun>> RunsAsync() =>
        WithDbAsync(async db => (await db.AggregationRuns.AsNoTracking().ToListAsync()).ToDictionary(r => r.Day));

    protected static async Task<NpgsqlConnection> OpenHolderAsync(string lockName)
    {
        var connection = new NpgsqlConnection(PostgresFixture.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("SELECT pg_advisory_lock(hashtextextended(@n, 0))", connection);
        command.Parameters.AddWithValue("n", lockName);
        await command.ExecuteNonQueryAsync();
        return connection;
    }

    [Fact]
    public void SelectDays_is_today_yesterday_then_missing_or_failed_days_newest_first()
    {
        var statuses = new Dictionary<DateOnly, string>();
        for (var i = 2; i < AnalyticsAggregationService.WindowDays; i++)
        {
            statuses[Today.AddDays(-i)] = AggregationRun.Succeeded;
        }

        statuses[Today.AddDays(-5)] = AggregationRun.Failed;
        statuses.Remove(Today.AddDays(-3));
        statuses[Today.AddDays(-AnalyticsAggregationService.WindowDays)] = AggregationRun.Failed; // ngoài cửa sổ 90 ngày

        AnalyticsAggregationService.SelectDays(Today, statuses)
            .ShouldBe(new[] { Today, Yesterday, Today.AddDays(-3), Today.AddDays(-5) });
        AnalyticsAggregationService.SelectDays(Today, new Dictionary<DateOnly, string>()).Count.ShouldBe(AnalyticsAggregationService.WindowDays);
    }

    [Fact]
    public async Task First_run_computes_every_day_in_the_window_and_logs_a_Succeeded_run_for_each()
    {
        var visitor = Guid.NewGuid();
        await AddEventsAsync(
            PageViewAt(visitor, T0),
            PageViewAt(visitor, T0.AddMinutes(5)),
            PageViewAt(Guid.NewGuid(), T0.AddHours(-24)));
        await SubmitAsync(Consultation());

        var result = await Aggregation.RunAsync();

        result.Skipped.ShouldBeFalse();
        result.FailedDays.ShouldBeEmpty();
        result.SucceededDays.Count.ShouldBe(AnalyticsAggregationService.WindowDays);
        var runs = await RunsAsync();
        runs.Count.ShouldBe(AnalyticsAggregationService.WindowDays);
        runs.Values.ShouldAllBe(r => r.Status == AggregationRun.Succeeded && r.Error == null);

        var traffic = await TrafficAsync();
        traffic.Select(t => (t.Day, t.Visits, t.UniqueVisitors, t.PageViews)).ShouldBe(new[]
        {
            (Yesterday, 1, 1, 1),
            (Today, 1, 1, 2),
        });
        (await WithDbAsync(db => db.DailyLeads.AsNoTracking().ToListAsync())).Single().Count.ShouldBe(1);
    }

    [Fact]
    public async Task A_second_run_with_the_same_data_changes_nothing()
    {
        await AddEventsAsync(PageViewAt(Guid.NewGuid(), T0), PageViewAt(Guid.NewGuid(), T0.AddHours(-1), demo: true));
        await Aggregation.RunAsync();
        var before = (await TrafficAsync()).Select(t => (t.Day, t.IsDemo, t.Visits, t.UniqueVisitors, t.PageViews)).ToList();

        var second = await Aggregation.RunAsync();

        second.SucceededDays.Count.ShouldBe(AnalyticsAggregationService.WindowDays - 88); // chỉ hôm nay và hôm qua, ngày khác đã Succeeded
        (await TrafficAsync()).Select(t => (t.Day, t.IsDemo, t.Visits, t.UniqueVisitors, t.PageViews)).ShouldBe(before);
    }

    [Fact]
    public async Task A_run_is_skipped_while_another_connection_holds_the_advisory_lock()
    {
        await AddEventsAsync(PageViewAt(Guid.NewGuid(), T0));
        AnalyticsAggregationResult skipped;
        await using (var holder = await OpenHolderAsync(AnalyticsJobLocks.Aggregate))
        {
            skipped = await Aggregation.RunAsync();
        }

        skipped.Skipped.ShouldBeTrue();
        (await RunsAsync()).ShouldBeEmpty();
        (await TrafficAsync()).ShouldBeEmpty();

        // Khóa đã nhả (kết nối giữ khóa đóng): lần chạy kế chạy thật.
        (await Aggregation.RunAsync()).Skipped.ShouldBeFalse();
        (await TrafficAsync()).Single().PageViews.ShouldBe(1);
    }

    [Fact]
    public async Task The_aggregation_lock_does_not_block_the_retention_lock()
    {
        await using var holder = await OpenHolderAsync(AnalyticsJobLocks.Retention);

        (await Aggregation.RunAsync()).Skipped.ShouldBeFalse();
    }

    [Fact]
    public async Task Two_concurrent_runs_never_duplicate_or_corrupt_the_aggregate()
    {
        await AddEventsAsync(PageViewAt(Guid.NewGuid(), T0), PageViewAt(Guid.NewGuid(), T0.AddMinutes(1)));

        var results = await Task.WhenAll(Aggregation.RunAsync(), Aggregation.RunAsync());

        results.Count(r => !r.Skipped).ShouldBeGreaterThanOrEqualTo(1);
        (await TrafficAsync()).Single().PageViews.ShouldBe(2);
        (await RunsAsync()).Count.ShouldBe(AnalyticsAggregationService.WindowDays);
    }

    [Fact]
    public async Task A_failure_on_one_day_keeps_its_old_aggregate_logs_Failed_and_the_next_run_catches_up()
    {
        var visitor = Guid.NewGuid();
        await AddEventsAsync(PageViewAt(visitor, T0), PageViewAt(Guid.NewGuid(), T0.AddHours(-24)));
        await Aggregation.RunAsync();
        (await TrafficAsync()).Single(t => t.Day == Yesterday).PageViews.ShouldBe(1);

        // Thêm event cho hôm qua (ngày thứ hai trong thứ tự xử lý), rồi cài trigger làm INSERT của hôm qua nổ.
        await AddEventsAsync(PageViewAt(Guid.NewGuid(), T0.AddHours(-23)), PageViewAt(Guid.NewGuid(), T0.AddHours(-22)));
        await WithDbAsync(db => db.Database.ExecuteSqlRawAsync(
            """
            CREATE FUNCTION ana_test_fail() RETURNS trigger AS $$
            BEGIN
                IF NEW.day = DATE '2026-11-30' THEN RAISE EXCEPTION 'ana_test_fail: injected failure'; END IF;
                RETURN NEW;
            END $$ LANGUAGE plpgsql;
            CREATE TRIGGER ana_test_fail BEFORE INSERT ON ana_daily_traffic FOR EACH ROW EXECUTE FUNCTION ana_test_fail();
            """));
        try
        {
            var failed = await Aggregation.RunAsync();

            failed.FailedDays.ShouldBe(new[] { Yesterday });
            failed.SucceededDays.ShouldContain(Today);
            var traffic = await TrafficAsync();
            traffic.Single(t => t.Day == Yesterday).PageViews.ShouldBe(1); // aggregate cũ còn nguyên, không dở dang
            var runs = await RunsAsync();
            runs[Yesterday].Status.ShouldBe(AggregationRun.Failed);
            runs[Yesterday].Error.ShouldNotBeNullOrWhiteSpace();
            runs[Yesterday].Error!.ShouldContain("injected failure");
            runs[Today].Status.ShouldBe(AggregationRun.Succeeded);
        }
        finally
        {
            await WithDbAsync(db => db.Database.ExecuteSqlRawAsync(
                "DROP TRIGGER ana_test_fail ON ana_daily_traffic; DROP FUNCTION ana_test_fail();"));
        }

        var catchUp = await Aggregation.RunAsync();

        catchUp.FailedDays.ShouldBeEmpty();
        (await TrafficAsync()).Single(t => t.Day == Yesterday).PageViews.ShouldBe(3);
        (await RunsAsync())[Yesterday].Status.ShouldBe(AggregationRun.Succeeded);
        (await RunsAsync())[Yesterday].Error.ShouldBeNull();
    }

    [Fact]
    public async Task A_failed_old_day_is_retried_even_when_it_is_not_today_or_yesterday()
    {
        var old = Today.AddDays(-10);
        await WithDbAsync(db => db.Database.ExecuteSqlInterpolatedAsync(
            $"INSERT INTO ana_aggregation_runs (day, status, computed_at, error) VALUES ({old}, 'Failed', now(), 'earlier failure')"));
        var oldEvent = PageViewAt(Guid.NewGuid(), AnalyticsTime.StartOfDayUtc(old).AddHours(5));
        await AddEventsAsync(oldEvent);

        await Aggregation.RunAsync();

        (await RunsAsync())[old].Status.ShouldBe(AggregationRun.Succeeded);
        (await TrafficAsync()).Single(t => t.Day == old).PageViews.ShouldBe(1);
    }
}
