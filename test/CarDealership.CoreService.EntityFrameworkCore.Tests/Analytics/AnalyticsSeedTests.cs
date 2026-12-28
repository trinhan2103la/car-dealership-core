using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CarDealership.CoreService.Analytics.Seed;
using Microsoft.EntityFrameworkCore;
using Shouldly;
using Xunit;

namespace CarDealership.CoreService.Analytics;

/// <summary>
/// Task 8.29 (Ngày 236; Req 25.1-25.3, 25.13): seed event analytics giả chạy trên dữ liệu THẬT trong <c>seed/demo/analytics.json</c>:
/// <c>demo</c> 60 ngày <c>is_demo = true</c> idempotent và có aggregate ngay sau seed, <c>dev</c> thêm lô giả, <c>prod</c> không tạo event.
/// Đồng hồ giả: hôm nay = 2026-12-01 (giờ VN), nên khoảng seed là 2026-10-02 .. 2026-11-30.
/// </summary>
[Collection(CoreServiceTestConsts.CollectionDefinitionName)]
[Trait("Category", "Integration")]
public class AnalyticsSeedTests : AnalyticsJobTestBase
{
    private static readonly DateOnly FirstDemoDay = Today.AddDays(-60);

    private static string RepoSeedPath()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "seed", "demo");
            if (File.Exists(Path.Combine(candidate, "analytics.json")))
            {
                return candidate;
            }
        }

        throw new InvalidOperationException("Không tìm thấy seed/demo/analytics.json.");
    }

    private Task SeedAsync(string? environment, string? dataPath = null) =>
        GetRequiredService<AnalyticsDemoSeedContributor>().SeedAsync(new AnalyticsSeedOptions
        {
            Environment = environment,
            DataPath = dataPath ?? RepoSeedPath(),
        });

    private Task<int> EventCountAsync() => WithDbAsync(db => db.AnalyticsEvents.CountAsync());

    private static string TempSeedDir(string analyticsJson)
    {
        var dir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "seed-" + Guid.NewGuid().ToString("N"))).FullName;
        File.WriteAllText(Path.Combine(dir, "analytics.json"), analyticsJson);
        return dir;
    }

    [Fact]
    public async Task Demo_creates_sixty_days_of_demo_events_and_running_again_adds_nothing()
    {
        await SeedAsync("demo");

        var events = await WithDbAsync(db => db.AnalyticsEvents.AsNoTracking().ToListAsync());
        events.Count.ShouldBeGreaterThan(60 * 12);
        events.ShouldAllBe(e => e.IsDemo);
        events.ShouldAllBe(e => e.Device == "desktop" || e.Device == "mobile" || e.Device == "tablet");
        events.ShouldAllBe(e => !e.Path.Contains('?') && e.Path.StartsWith('/'));

        var days = events.Select(e => AnalyticsTime.DayOf(e.ClientAt)).Distinct().OrderBy(d => d).ToList();
        days.Count.ShouldBe(60);
        days.First().ShouldBe(FirstDemoDay);
        days.Last().ShouldBe(Yesterday);

        await SeedAsync("demo");
        await SeedAsync("demo");

        (await EventCountAsync()).ShouldBe(events.Count);
    }

    [Fact]
    public async Task Demo_runs_the_aggregation_right_after_seeding_so_the_dashboard_has_numbers()
    {
        await SeedAsync("demo");

        var traffic = await TrafficAsync();
        traffic.ShouldAllBe(t => t.IsDemo);
        traffic.Select(t => t.Day).Distinct().Count().ShouldBe(60);
        traffic.ShouldAllBe(t => t.Visits > 0 && t.UniqueVisitors > 0 && t.PageViews >= t.Visits);

        var runs = await RunsAsync();
        for (var day = FirstDemoDay; day <= Yesterday; day = day.AddDays(1))
        {
            runs[day].Status.ShouldBe(AggregationRun.Succeeded);
        }

        // Cùng một lần seed thứ hai: aggregate chạy lại ra đúng cùng số liệu.
        var before = traffic.Select(t => (t.Day, t.Visits, t.UniqueVisitors, t.PageViews)).ToList();
        await SeedAsync("demo");
        (await TrafficAsync()).Select(t => (t.Day, t.Visits, t.UniqueVisitors, t.PageViews)).ShouldBe(before);
    }

    [Fact]
    public async Task Published_car_models_get_car_detail_views_and_the_models_dashboard_rows()
    {
        var model = await CreatePublishedModelAsync();

        await SeedAsync("demo");

        var views = await WithDbAsync(db => db.AnalyticsEvents.AsNoTracking()
            .Where(e => e.Type == AnalyticsEvent.CarDetailView).ToListAsync());
        views.Count.ShouldBeGreaterThan(0);
        views.ShouldAllBe(e => e.IsDemo && e.CarModelId == model && e.Path.StartsWith("/cars/"));

        var carViews = await WithDbAsync(db => db.DailyCarViews.AsNoTracking().ToListAsync());
        carViews.Count.ShouldBeGreaterThan(0);
        carViews.ShouldAllBe(v => v.IsDemo && v.CarModelId == model && v.Views > 0);

        var count = await EventCountAsync();
        await SeedAsync("demo");
        (await EventCountAsync()).ShouldBe(count);
    }

    [Fact]
    public async Task Without_catalog_only_page_views_are_seeded()
    {
        await SeedAsync("demo");

        (await WithDbAsync(db => db.AnalyticsEvents.CountAsync(e => e.Type == AnalyticsEvent.CarDetailView))).ShouldBe(0);
        (await WithDbAsync(db => db.AnalyticsEvents.CountAsync(e => e.CarModelId != null))).ShouldBe(0);
    }

    [Fact]
    public async Task Dev_adds_the_fake_batch_on_top_of_demo_and_is_idempotent_across_environments()
    {
        await SeedAsync("demo");
        var demoCount = await EventCountAsync();

        await SeedAsync("dev");
        var devCount = await EventCountAsync();
        devCount.ShouldBeGreaterThan(demoCount);

        await SeedAsync("dev");
        await SeedAsync("demo");
        (await EventCountAsync()).ShouldBe(devCount);

        (await WithDbAsync(db => db.AnalyticsEvents.AllAsync(e => e.IsDemo))).ShouldBeTrue();
        (await TrafficAsync()).ShouldAllBe(t => t.IsDemo);
    }

    [Theory]
    [InlineData("prod")]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public async Task Prod_or_unset_environment_creates_no_events_and_runs_no_aggregation(string? environment)
    {
        await SeedAsync(environment);

        (await EventCountAsync()).ShouldBe(0);
        (await RunsAsync()).ShouldBeEmpty();
        (await TrafficAsync()).ShouldBeEmpty();
    }

    [Fact]
    public async Task Unknown_environment_fails_loudly_and_creates_nothing()
    {
        var ex = await Should.ThrowAsync<InvalidOperationException>(() => SeedAsync("staging"));

        ex.Message.ShouldContain("dev, demo hoặc prod");
        (await EventCountAsync()).ShouldBe(0);
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData("""{ "demo": { "batchKey": "", "days": 60 } }""")]
    [InlineData(
        """
        { "demo": { "batchKey": "a", "days": 86, "visitorsPerDay": {"min":1,"max":2}, "pagesPerVisit": {"min":1,"max":2},
          "carDetailRatio": 0.1, "devices": {"desktop":1}, "referrerDomains": [""], "paths": ["/"] },
          "dev":  { "batchKey": "b", "days": 5, "visitorsPerDay": {"min":1,"max":2}, "pagesPerVisit": {"min":1,"max":2},
          "carDetailRatio": 0.1, "devices": {"desktop":1}, "referrerDomains": [""], "paths": ["/"] } }
        """)]
    [InlineData(
        """
        { "demo": { "batchKey": "a", "days": 5, "visitorsPerDay": {"min":1,"max":2}, "pagesPerVisit": {"min":1,"max":2},
          "carDetailRatio": 0.1, "devices": {"desktop":1}, "referrerDomains": [""], "paths": ["/cars?x=1"] },
          "dev":  { "batchKey": "b", "days": 5, "visitorsPerDay": {"min":1,"max":2}, "pagesPerVisit": {"min":1,"max":2},
          "carDetailRatio": 0.1, "devices": {"desktop":1}, "referrerDomains": [""], "paths": ["/"] } }
        """)]
    public async Task Invalid_seed_data_fails_loudly_and_writes_nothing(string json)
    {
        await Should.ThrowAsync<InvalidOperationException>(() => SeedAsync("demo", TempSeedDir(json)));

        (await EventCountAsync()).ShouldBe(0);
        (await RunsAsync()).ShouldBeEmpty();
    }

    [Fact]
    public async Task Missing_seed_file_fails_loudly()
    {
        var empty = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "seed-" + Guid.NewGuid().ToString("N"))).FullName;

        var ex = await Should.ThrowAsync<InvalidOperationException>(() => SeedAsync("demo", empty));

        ex.Message.ShouldContain("analytics.json");
        (await EventCountAsync()).ShouldBe(0);
    }

    [Fact]
    public void Generation_is_deterministic_and_stays_inside_the_requested_days()
    {
        var seed = AnalyticsSeedLoader.Load(RepoSeedPath());
        var models = new[] { (Guid.Parse("11111111-1111-1111-1111-111111111111"), "vios") };

        var first = AnalyticsSeedLoader.Generate(seed.Demo, Today, models);
        var second = AnalyticsSeedLoader.Generate(seed.Demo, Today, models);

        second.ShouldBe(first);
        first.Select(e => AnalyticsTime.DayOf(e.ClientAtUtc)).Min().ShouldBe(FirstDemoDay);
        first.Select(e => AnalyticsTime.DayOf(e.ClientAtUtc)).Max().ShouldBe(Yesterday);
        first.Select(e => (e.VisitorId, e.Type, e.Path, e.ClientAtUtc)).Distinct().Count().ShouldBe(first.Count);
        first.ShouldAllBe(e => e.ClientAtUtc.Kind == DateTimeKind.Utc);
    }
}
