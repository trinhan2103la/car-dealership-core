using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Shouldly;
using Xunit;
using Xunit.Abstractions;

namespace CarDealership.CoreService.Analytics;

/// <summary>
/// Task 8.22 (Req 20.10): p95 của dashboard 366 ngày trên dữ liệu seed lớn ở tầng Core (không tính cold start). Chỉ đo
/// <see cref="IAnalyticsDashboardAppService"/> trong tiến trình với PostgreSQL thật; p95 đầu-cuối của BFF đo bằng k6
/// (<c>car-dealership-bff/perf/k6/dashboard.js</c>), cùng ngưỡng 1000 ms.
/// </summary>
[Collection(CoreServiceTestConsts.CollectionDefinitionName)]
[Trait("Category", "Integration")]
public class DashboardPerformanceTests : DashboardTestBase
{
    private readonly ITestOutputHelper _output;

    public DashboardPerformanceTests(ITestOutputHelper output)
    {
        _output = output;
    }

    [Fact]
    public async Task Dashboard_366_days_p95_is_under_one_second_on_the_seed()
    {
        var showrooms = new List<Guid>();
        for (var i = 0; i < 5; i++)
        {
            showrooms.Add(await CreateShowroomAsync($"Showroom perf {i}"));
        }
        for (var i = 0; i < 12; i++)
        {
            await CreatePublishedModelAsync($"perf{i:00}");
        }
        var today = AnalyticsTime.DayOf(TestClock.Now);
        var rows = await WithDbAsync(async db =>
        {
            var from = today.AddDays(-365);
            await db.Database.ExecuteSqlRawAsync(
                """
                CREATE TEMP TABLE _d AS SELECT d::date AS day FROM generate_series({0}::date, {1}::date, interval '1 day') AS d;
                CREATE TEMP TABLE _m AS SELECT id, row_number() OVER (ORDER BY id) AS rn FROM cat_car_models;
                CREATE TEMP TABLE _s AS SELECT id, row_number() OVER (ORDER BY id) AS rn FROM shr_showrooms;
                INSERT INTO ana_daily_traffic (day, is_demo, visits, unique_visitors, page_views)
                  SELECT day, false, 300 + (extract(doy FROM day)::int % 50), 200 + (extract(doy FROM day)::int % 30), 900 + (extract(doy FROM day)::int % 80) FROM _d;
                INSERT INTO ana_daily_car_views (day, car_model_id, is_demo, views, unique_viewers)
                  SELECT d.day, m.id, false, 5 + ((extract(doy FROM d.day)::int + m.rn) % 40), 3 FROM _d d CROSS JOIN _m m;
                INSERT INTO ana_daily_leads (day, lead_type, showroom_id, car_model_id, is_demo, count)
                  SELECT d.day, t.lead_type, s.id, m.id, false, 1 + ((extract(doy FROM d.day)::int + s.rn + m.rn) % 6)
                  FROM _d d CROSS JOIN (VALUES ('Consultation'), ('TestDrive'), ('ShowroomContact')) AS t(lead_type) CROSS JOIN _s s CROSS JOIN _m m;
                INSERT INTO ana_daily_test_drives (day, status, showroom_id, car_model_id, is_demo, count)
                  SELECT d.day, t.status, s.id, m.id, false, 1 + ((extract(doy FROM d.day)::int + s.rn + m.rn) % 4)
                  FROM _d d CROSS JOIN (VALUES ('Registered'), ('Confirmed'), ('Completed'), ('Cancelled')) AS t(status) CROSS JOIN _s s CROSS JOIN _m m;
                INSERT INTO ana_aggregation_runs (day, status, computed_at) SELECT day, 'Succeeded', now() FROM _d;
                DROP TABLE _d; DROP TABLE _m; DROP TABLE _s;
                """,
                from.ToString("yyyy-MM-dd"), today.ToString("yyyy-MM-dd"));
            return await db.DailyLeads.CountAsync() + await db.DailyTestDrives.CountAsync() + await db.DailyCarViews.CountAsync();
        });
        rows.ShouldBeGreaterThan(50_000);

        var granularities = new[] { DashboardGranularity.Day, DashboardGranularity.Week, DashboardGranularity.Month };
        var input = (DashboardGranularity g) => Range(today.AddDays(-365), today, g);
        for (var i = 0; i < 6; i++)
        {
            await AsAdminDashboardAsync(input(granularities[i % 3])); // làm nóng, không tính cold start
        }

        var times = new List<double>();
        for (var i = 0; i < 60; i++)
        {
            var watch = Stopwatch.StartNew();
            var result = await AsAdminDashboardAsync(input(granularities[i % 3]));
            watch.Stop();
            times.Add(watch.Elapsed.TotalMilliseconds);
            result.Totals.Visits.ShouldBeGreaterThan(0);
        }

        var p95 = times.OrderBy(t => t).ElementAt((int)Math.Ceiling(times.Count * 0.95) - 1);
        _output.WriteLine($"rows={rows} calls={times.Count} p50={times.OrderBy(t => t).ElementAt(times.Count / 2):F1}ms p95={p95:F1}ms max={times.Max():F1}ms");
        p95.ShouldBeLessThan(1000);
    }
}
