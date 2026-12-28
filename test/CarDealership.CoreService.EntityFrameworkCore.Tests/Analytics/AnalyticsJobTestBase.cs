using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CarDealership.CoreService.EntityFrameworkCore;
using CarDealership.CoreService.Leads;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CarDealership.CoreService.Analytics;

/// <summary>Nền chung cho test job analytics (aggregate, retention): hôm nay/hôm qua theo đồng hồ giả, thêm event, đọc aggregate và run log, giữ khóa advisory từ kết nối khác.</summary>
public abstract class AnalyticsJobTestBase : LeadTestBase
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
}
