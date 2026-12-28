using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CarDealership.CoreService.Analytics;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.DependencyInjection;
using Volo.Abp.EntityFrameworkCore;

namespace CarDealership.CoreService.EntityFrameworkCore.Analytics;

/// <summary>
/// Ghi ingest bằng DbContext của unit of work hiện tại: <c>AddRange</c> + <c>SaveChanges</c> cho event, SQL tham số hóa
/// <c>INSERT … ON CONFLICT (day, reason) DO UPDATE SET count = count + EXCLUDED.count</c> cho drop counter. Cả hai cùng một
/// transaction của unit of work nên không bao giờ ghi dở (Req 18.7).
/// </summary>
public class AnalyticsIngestStore : IAnalyticsIngestStore, ITransientDependency
{
    private readonly IDbContextProvider<CoreServiceDbContext> _dbContextProvider;

    public AnalyticsIngestStore(IDbContextProvider<CoreServiceDbContext> dbContextProvider)
    {
        _dbContextProvider = dbContextProvider;
    }

    public virtual async Task<IReadOnlySet<Guid>> FindExistingCarModelsAsync(IReadOnlyCollection<Guid> ids)
    {
        var db = await _dbContextProvider.GetDbContextAsync();
        var list = ids.ToList();
        var found = await db.Set<CarDealership.CoreService.Catalog.CarModels.CarModel>()
            .AsNoTracking()
            .Where(m => list.Contains(m.Id))
            .Select(m => m.Id)
            .ToListAsync();
        return found.ToHashSet();
    }

    public virtual async Task SaveAsync(
        IReadOnlyList<AnalyticsEventRow> events,
        IReadOnlyDictionary<string, long> drops,
        DateOnly day,
        DateTime receivedAtUtc,
        bool isDemo)
    {
        var db = await _dbContextProvider.GetDbContextAsync();

        if (events.Count > 0)
        {
            db.AnalyticsEvents.AddRange(events.Select(e => new AnalyticsEvent
            {
                Type = e.Type,
                VisitorId = e.VisitorId,
                Path = e.Path,
                CarModelId = e.CarModelId,
                ReferrerDomain = e.ReferrerDomain,
                Device = e.Device,
                ClientAt = e.ClientAtUtc,
                ReceivedAt = receivedAtUtc,
                IsDemo = isDemo,
            }));
            await db.SaveChangesAsync();
        }

        foreach (var (reason, count) in drops.OrderBy(d => d.Key, StringComparer.Ordinal))
        {
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"INSERT INTO ana_drop_counters (day, reason, count) VALUES ({day}, {reason}, {count}) ON CONFLICT (day, reason) DO UPDATE SET count = ana_drop_counters.count + EXCLUDED.count");
        }
    }
}
