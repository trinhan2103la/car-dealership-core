using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CarDealership.CoreService.Analytics;
using CarDealership.CoreService.Catalog.CarModels;
using CarDealership.CoreService.Leads;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.DependencyInjection;
using Volo.Abp.EntityFrameworkCore;

namespace CarDealership.CoreService.EntityFrameworkCore.Analytics;

/// <summary>
/// Đọc dashboard bằng truy vấn nhóm theo ngày trên <c>ana_daily_*</c> (không đọc raw, trừ Unique_Visitor, Req 20.10): mỗi bảng
/// một truy vấn <c>GROUP BY day, ...</c> nên số dòng trả về tỷ lệ với số ngày, không với số event. Tất cả chỉ đọc, không tracking.
/// </summary>
public class AnalyticsDashboardStore : IAnalyticsDashboardStore, ITransientDependency
{
    public const int TopCarModelLimit = 10;

    private readonly IDbContextProvider<CoreServiceDbContext> _dbContextProvider;

    public AnalyticsDashboardStore(IDbContextProvider<CoreServiceDbContext> dbContextProvider)
    {
        _dbContextProvider = dbContextProvider;
    }

    public virtual async Task<DashboardData> LoadAsync(DashboardFilter f)
    {
        var db = await _dbContextProvider.GetDbContextAsync();
        var days = new Dictionary<DateOnly, DayMetrics>();
        void Add(DateOnly day, Func<DayMetrics, DayMetrics> change) =>
            days[day] = change(days.TryGetValue(day, out var current) ? current : DayMetrics.Zero);

        // Traffic: không có chiều Showroom/CarModel nên bộ lọc đó không áp dụng.
        var traffic = await db.DailyTraffic.AsNoTracking()
            .Where(t => t.Day >= f.From && t.Day <= f.To && (f.IncludeDemo || !t.IsDemo))
            .GroupBy(t => new { t.Day, t.IsDemo })
            .Select(g => new
            {
                g.Key.Day, g.Key.IsDemo,
                Visits = g.Sum(t => (long)t.Visits), Unique = g.Sum(t => (long)t.UniqueVisitors), Pages = g.Sum(t => (long)t.PageViews),
            })
            .ToListAsync();
        foreach (var t in traffic)
        {
            Add(t.Day, m => m with { Visits = m.Visits + t.Visits, UniqueVisitors = m.UniqueVisitors + t.Unique, PageViews = m.PageViews + t.Pages });
        }

        var carViews = await db.DailyCarViews.AsNoTracking()
            .Where(v => v.Day >= f.From && v.Day <= f.To && (f.IncludeDemo || !v.IsDemo))
            .Where(v => f.CarModelId == null || v.CarModelId == f.CarModelId)
            .GroupBy(v => new { v.Day, v.CarModelId, v.IsDemo })
            .Select(g => new { g.Key.Day, g.Key.CarModelId, g.Key.IsDemo, Views = g.Sum(v => (long)v.Views) })
            .ToListAsync();
        foreach (var v in carViews.GroupBy(v => v.Day))
        {
            var sum = v.Sum(x => x.Views);
            Add(v.Key, m => m with { CarDetailViews = m.CarDetailViews + sum });
        }

        var leadsBlocked = f.AllowedShowrooms is { Count: 0 };
        var leads = new List<(DateOnly Day, string Type, bool IsDemo, long Count)>();
        var testDrives = new List<(DateOnly Day, string Status, bool IsDemo, long Count)>();
        if (!leadsBlocked)
        {
            // Lead không gắn Showroom (UUID zero) vẫn tính cho user có scope (Req 12.8).
            var allowed = f.AllowedShowrooms?.Append(AnalyticsAggregateKeys.None).ToList();
            leads = (await db.DailyLeads.AsNoTracking()
                .Where(l => l.Day >= f.From && l.Day <= f.To && (f.IncludeDemo || !l.IsDemo))
                .Where(l => f.ShowroomId == null || l.ShowroomId == f.ShowroomId)
                .Where(l => f.CarModelId == null || l.CarModelId == f.CarModelId)
                .Where(l => allowed == null || allowed.Contains(l.ShowroomId))
                .GroupBy(l => new { l.Day, l.LeadType, l.IsDemo })
                .Select(g => new { g.Key.Day, g.Key.LeadType, g.Key.IsDemo, Count = g.Sum(l => (long)l.Count) })
                .ToListAsync())
                .Select(x => (x.Day, x.LeadType, x.IsDemo, x.Count)).ToList();
            testDrives = (await db.DailyTestDrives.AsNoTracking()
                .Where(l => l.Day >= f.From && l.Day <= f.To && (f.IncludeDemo || !l.IsDemo))
                .Where(l => f.ShowroomId == null || l.ShowroomId == f.ShowroomId)
                .Where(l => f.CarModelId == null || l.CarModelId == f.CarModelId)
                .Where(l => allowed == null || allowed.Contains(l.ShowroomId))
                .GroupBy(l => new { l.Day, l.Status, l.IsDemo })
                .Select(g => new { g.Key.Day, g.Key.Status, g.Key.IsDemo, Count = g.Sum(l => (long)l.Count) })
                .ToListAsync())
                .Select(x => (x.Day, x.Status, x.IsDemo, x.Count)).ToList();
        }
        foreach (var l in leads)
        {
            Add(l.Day, m => l.Type switch
            {
                nameof(LeadType.Consultation) => m with { LeadConsultation = m.LeadConsultation + l.Count },
                nameof(LeadType.TestDrive) => m with { LeadTestDrive = m.LeadTestDrive + l.Count },
                nameof(LeadType.ShowroomContact) => m with { LeadShowroomContact = m.LeadShowroomContact + l.Count },
                _ => m,
            });
        }
        foreach (var t in testDrives)
        {
            Add(t.Day, m => t.Status switch
            {
                nameof(LeadStatus.Registered) => m with { TestDriveRegistered = m.TestDriveRegistered + t.Count },
                nameof(LeadStatus.Confirmed) => m with { TestDriveConfirmed = m.TestDriveConfirmed + t.Count },
                nameof(LeadStatus.Completed) => m with { TestDriveCompleted = m.TestDriveCompleted + t.Count },
                nameof(LeadStatus.Cancelled) => m with { TestDriveCancelled = m.TestDriveCancelled + t.Count },
                _ => m,
            });
        }

        var demo = new DemoFlags(
            Traffic: traffic.Any(t => t.IsDemo && (t.Visits > 0 || t.Pages > 0)),
            CarViews: carViews.Any(v => v.IsDemo && v.Views > 0),
            Leads: leads.Any(l => l.IsDemo && l.Count > 0),
            TestDrives: testDrives.Any(t => t.IsDemo && t.Count > 0));

        var top = await LoadTopCarModelsAsync(db, carViews.Select(v => (v.CarModelId, v.Views, v.IsDemo)));

        var lastComputed = await db.AggregationRuns.AsNoTracking()
            .Where(r => r.Day >= f.From && r.Day <= f.To && r.Status == AggregationRun.Succeeded)
            .MaxAsync(r => (DateTime?)r.ComputedAt);

        return new DashboardData(days, demo, top, lastComputed is { } at ? DateTime.SpecifyKind(at, DateTimeKind.Utc) : null);
    }

    public virtual async Task<long> CountDistinctVisitorsAsync(DateOnly from, DateOnly to, bool includeDemo)
    {
        var db = await _dbContextProvider.GetDbContextAsync();
        var start = AnalyticsTime.StartOfDayUtc(from);
        var end = AnalyticsTime.StartOfDayUtc(to.AddDays(1));
        return await db.AnalyticsEvents.AsNoTracking()
            .Where(e => e.Type == AnalyticsEvent.PageView && e.ClientAt >= start && e.ClientAt < end && (includeDemo || !e.IsDemo))
            .Select(e => e.VisitorId)
            .Distinct()
            .LongCountAsync();
    }

    /// <summary>
    /// Top 10 theo <c>Σ views DESC, slug ASC</c>, bỏ xe có tổng 0 (Req 20.1). Slug lấy từ CarModel nên tie-break làm ở đây;
    /// CarModel đã bị xóa khỏi catalog (không còn slug để hiển thị) bị bỏ khỏi danh sách.
    /// </summary>
    private static async Task<IReadOnlyList<TopCarModelRow>> LoadTopCarModelsAsync(
        CoreServiceDbContext db, IEnumerable<(Guid CarModelId, long Views, bool IsDemo)> rows)
    {
        var totals = rows
            .GroupBy(r => r.CarModelId)
            .Select(g => (Id: g.Key, Views: g.Sum(r => r.Views), Demo: g.Any(r => r.IsDemo && r.Views > 0)))
            .Where(t => t.Views > 0)
            .ToList();
        if (totals.Count == 0)
        {
            return Array.Empty<TopCarModelRow>();
        }
        var ids = totals.Select(t => t.Id).ToList();
        var models = (await db.Set<CarModel>().AsNoTracking()
            .Where(m => ids.Contains(m.Id))
            .Select(m => new { m.Id, m.Name, m.Slug })
            .ToListAsync()).ToDictionary(m => m.Id);
        return totals
            .Where(t => models.ContainsKey(t.Id))
            .Select(t => new TopCarModelRow(t.Id, models[t.Id].Name, models[t.Id].Slug, t.Views, t.Demo))
            .OrderByDescending(r => r.Views)
            .ThenBy(r => r.Slug, StringComparer.Ordinal)
            .Take(TopCarModelLimit)
            .ToList();
    }
}
