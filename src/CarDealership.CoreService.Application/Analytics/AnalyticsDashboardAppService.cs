using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CarDealership.CoreService.Identity;
using CarDealership.CoreService.Identity.Permissions;
using CarDealership.CoreService.Showrooms;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;
using Volo.Abp.Identity;

namespace CarDealership.CoreService.Analytics;

/// <summary>
/// Dashboard analytics (Req 19.8, 19.9, 20.1-20.12). Cần <c>Analytics.View</c>. Mọi chỉ số lấy từ <c>ana_daily_*</c>, ngoại trừ
/// Unique_Visitor của tuần/tháng/khoảng: tính lại bằng <c>COUNT(DISTINCT)</c> trên raw, và <c>null</c> + <c>available=false</c>
/// khi kỳ chạm ngày đã bị retention xóa raw. Lead/Test_Drive/tử số Conversion_Rate bị giới hạn theo Showroom_Scope; ở môi
/// trường không phải demo, Demo_Data bị loại.
/// </summary>
[Authorize(AppPermissions.AnalyticsView)]
public class AnalyticsDashboardAppService : CoreServiceAppService, IAnalyticsDashboardAppService
{
    public const int DefaultRangeDays = 30;
    public const int MaxRangeDays = 366;

    private readonly IAnalyticsDashboardStore _store;
    private readonly ShowroomScopeFilter _scope;
    private readonly IIdentityUserRepository _users;
    private readonly IOptions<AnalyticsOptions> _options;

    public AnalyticsDashboardAppService(
        IAnalyticsDashboardStore store,
        ShowroomScopeFilter scope,
        IIdentityUserRepository users,
        IOptions<AnalyticsOptions> options)
    {
        _store = store;
        _scope = scope;
        _users = users;
        _options = options;
    }

    public virtual async Task<DashboardDto> GetAsync(DashboardInput input)
    {
        var today = AnalyticsTime.DayOf(Clock.Now);
        var (from, to) = ResolveRange(input, today);
        var allowed = await ResolveScopeAsync();
        EnsureShowroomInScope(input.ShowroomId, allowed);

        var includeDemo = _options.Value.EventsAreDemo;
        var data = await _store.LoadAsync(new DashboardFilter(from, to, includeDemo, input.ShowroomId, input.CarModelId, allowed));

        var totals = data.Days.Values.Aggregate(DayMetrics.Zero, (sum, d) => sum.Plus(d));
        var buckets = PeriodBucketer.Bucketize(from, to, input.Granularity, data.Days);
        var rate = ConversionRate.Compute(totals.LeadTotal, totals.Visits);

        var series = new List<DashboardBucketDto>(buckets.Count);
        foreach (var bucket in buckets)
        {
            var dto = new DashboardBucketDto { Start = bucket.Start, End = bucket.End };
            Fill(dto, bucket.Metrics);
            dto.UniqueVisitors = input.Granularity == DashboardGranularity.Day
                ? new UniqueVisitorsDto { Value = bucket.Metrics.UniqueVisitors, Available = true }
                : await UniqueFromRawAsync(bucket.Start, bucket.End, today, includeDemo);
            series.Add(dto);
        }

        var result = new DashboardDto
        {
            From = from,
            To = to,
            Granularity = input.Granularity,
            ConversionRate = new ConversionRateDto { Value = rate, Label = rate is null ? ConversionRate.UndefinedLabel : null },
            Series = series,
            TopCarModels = data.TopCarModels
                .Select(m => new TopCarModelDto { CarModelId = m.CarModelId, Name = m.Name, Slug = m.Slug, Views = m.Views, ContainsDemoData = m.ContainsDemoData })
                .ToList(),
            ContainsDemoData = data.Demo.Any,
            DemoData = new DemoDataFlagsDto
            {
                Visits = data.Demo.Traffic,
                UniqueVisitors = data.Demo.Traffic,
                PageViews = data.Demo.Traffic,
                CarDetailViews = data.Demo.CarViews,
                TopCarModels = data.Demo.CarViews,
                Leads = data.Demo.Leads,
                TestDrives = data.Demo.TestDrives,
                ConversionRate = data.Demo.Traffic || data.Demo.Leads,
            },
            ScopeRestricted = allowed is not null,
            LastUpdatedAt = data.LastComputedAtUtc is { } at ? TruncateToMinute(at) : null,
        };
        Fill(result.Totals, totals);
        result.Totals.UniqueVisitors = await UniqueFromRawAsync(from, to, today, includeDemo);
        return result;
    }

    /// <summary>Khoảng 1-366 ngày (gồm hai biên); bỏ trống thì 30 ngày gần nhất đến hết hôm nay. Sai thì 400 theo trường.</summary>
    public static (DateOnly From, DateOnly To) ResolveRange(DashboardInput input, DateOnly today)
    {
        var to = input.To ?? today;
        var from = input.From ?? to.AddDays(-(DefaultRangeDays - 1));
        var errors = new FieldErrors();
        if (!Enum.IsDefined(input.Granularity))
        {
            errors.Add("granularity", "Độ chi tiết phải là Day, Week hoặc Month.");
        }
        if (from > to)
        {
            errors.Add("from", "Ngày bắt đầu phải trước hoặc bằng ngày kết thúc.");
        }
        else if (to.DayNumber - from.DayNumber + 1 > MaxRangeDays)
        {
            errors.Add("to", $"Khoảng thời gian tối đa {MaxRangeDays} ngày (gồm hai biên).");
        }
        errors.ThrowIfAny();
        return (from, to);
    }

    /// <summary>
    /// Null = không giới hạn. User có scope: danh sách Showroom của họ. User có Role SalesStaff mà scope rỗng: danh sách rỗng
    /// (Lead, Test_Drive và tử số về 0, Req 20.11); <see cref="ShowroomScopeFilter"/> coi scope rỗng là không giới hạn nên cần
    /// kiểm Role riêng ở đây.
    /// </summary>
    private async Task<IReadOnlyList<Guid>?> ResolveScopeAsync()
    {
        var scope = await _scope.GetScopeAsync();
        if (scope is not null)
        {
            return scope;
        }
        if (CurrentUser.Id is { } userId)
        {
            var roles = await _users.GetRoleNamesAsync(userId);
            if (roles.Contains(AppRoles.SalesStaff, StringComparer.Ordinal))
            {
                return Array.Empty<Guid>();
            }
        }
        return null;
    }

    private static void EnsureShowroomInScope(Guid? showroomId, IReadOnlyList<Guid>? allowed)
    {
        if (showroomId is { } id && allowed is not null && !allowed.Contains(id))
        {
            new FieldErrors().Add("showroomId", "Showroom nằm ngoài phạm vi (Showroom_Scope) của bạn.").ThrowIfAny();
        }
    }

    private async Task<UniqueVisitorsDto> UniqueFromRawAsync(DateOnly start, DateOnly end, DateOnly today, bool includeDemo)
    {
        if (!PeriodBucketer.IsRawAvailable(start, today, AnalyticsRetentionService.RetentionDays))
        {
            return new UniqueVisitorsDto { Value = null, Available = false };
        }
        return new UniqueVisitorsDto { Value = await _store.CountDistinctVisitorsAsync(start, end, includeDemo), Available = true };
    }

    private static void Fill(DashboardMetricsDto dto, DayMetrics m)
    {
        dto.Visits = m.Visits;
        dto.PageViews = m.PageViews;
        dto.CarDetailViews = m.CarDetailViews;
        dto.Leads = new LeadCountsDto
        {
            Consultation = m.LeadConsultation,
            TestDrive = m.LeadTestDrive,
            ShowroomContact = m.LeadShowroomContact,
            Total = m.LeadTotal,
        };
        dto.TestDrives = new TestDriveCountsDto
        {
            Registered = m.TestDriveRegistered,
            Confirmed = m.TestDriveConfirmed,
            Completed = m.TestDriveCompleted,
            Cancelled = m.TestDriveCancelled,
        };
    }

    private static DateTime TruncateToMinute(DateTime utc)
    {
        var u = DateTime.SpecifyKind(utc.ToUniversalTime(), DateTimeKind.Utc);
        return new DateTime(u.Ticks - u.Ticks % TimeSpan.TicksPerMinute, DateTimeKind.Utc);
    }
}
