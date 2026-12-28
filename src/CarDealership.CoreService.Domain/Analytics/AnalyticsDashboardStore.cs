using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace CarDealership.CoreService.Analytics;

/// <summary>
/// Bộ lọc đọc dashboard. <see cref="AllowedShowrooms"/> khác null nghĩa là user bị giới hạn Showroom_Scope: Lead/Test_Drive chỉ
/// tính Showroom thuộc danh sách cộng Lead không gắn Showroom (Req 12.8); danh sách rỗng thì hai chỉ số đó là 0 (Req 20.11).
/// <see cref="ShowroomId"/>/<see cref="CarModelId"/> chỉ lọc các bảng có chiều đó (Lead, Test_Drive; CarModel còn lọc lượt xem xe).
/// </summary>
public sealed record DashboardFilter(
    DateOnly From,
    DateOnly To,
    bool IncludeDemo,
    Guid? ShowroomId,
    Guid? CarModelId,
    IReadOnlyList<Guid>? AllowedShowrooms);

/// <summary>Cờ "có ít nhất một bản ghi Demo_Data" theo nhóm số liệu (Req 20.8).</summary>
public readonly record struct DemoFlags(bool Traffic, bool CarViews, bool Leads, bool TestDrives)
{
    public bool Any => Traffic || CarViews || Leads || TestDrives;
}

public sealed record TopCarModelRow(Guid CarModelId, string Name, string Slug, long Views, bool ContainsDemoData);

/// <summary>Số liệu đã cộng theo ngày cho khoảng được hỏi (đã áp bộ lọc, scope và chế độ demo).</summary>
public sealed record DashboardData(
    IReadOnlyDictionary<DateOnly, DayMetrics> Days,
    DemoFlags Demo,
    IReadOnlyList<TopCarModelRow> TopCarModels,
    DateTime? LastComputedAtUtc);

/// <summary>Đọc <c>ana_daily_*</c> và raw cho dashboard (Req 20.10: số liệu tính từ Daily_Aggregate). Cài đặt ở lớp EF.</summary>
public interface IAnalyticsDashboardStore
{
    Task<DashboardData> LoadAsync(DashboardFilter filter);

    /// <summary><c>COUNT(DISTINCT visitor_id)</c> trên raw <c>page_view</c> có <c>client_at</c> trong các ngày VN <c>[from, to]</c> (Req 19.8).</summary>
    Task<long> CountDistinctVisitorsAsync(DateOnly from, DateOnly to, bool includeDemo);
}
