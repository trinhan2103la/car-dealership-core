using System;
using System.Collections.Generic;
using System.Linq;

namespace CarDealership.CoreService.Analytics;

/// <summary>
/// Dữ kiện của một Lead cho aggregate. Dùng chuỗi (tên enum) thay vì kiểu của module Leads để module Analytics không phụ thuộc
/// namespace nội bộ của Leads (NetArchTest). <c>Status</c> là trạng thái HIỆN TẠI; <c>CreatedAtUtc</c> quyết định ngày tính.
/// </summary>
public sealed record LeadFact(
    string Type,
    string Status,
    bool IsDemo,
    Guid? ShowroomId,
    Guid? CarModelId,
    DateTime CreatedAtUtc);

/// <summary>
/// Hàm thuần đếm Lead và Test_Drive theo ngày (Req 19.2, 19.3, 25.13):
/// <list type="bullet">
/// <item>Lead và Test_Drive_Appointment tính vào NGÀY TẠO Lead (giờ VN), không phải ngày đổi trạng thái.</item>
/// <item>Lead trạng thái <c>Spam</c> bị loại khỏi cả hai bảng.</item>
/// <item><c>includeDemo = false</c> (chế độ dữ liệu thật) loại Lead là Demo_Data; <c>true</c> giữ lại và tách bằng khóa <c>is_demo</c>
/// để dashboard lọc sau (ở <c>demo</c> luôn tính và gắn nhãn).</item>
/// <item>Test_Drive_Count theo trạng thái tại lần aggregate này: Lead lái thử đổi trạng thái thì lần chạy lại của ngày tạo
/// cho kết quả mới.</item>
/// <item>Showroom hoặc CarModel không có được thay bằng <see cref="AnalyticsAggregateKeys.None"/> (UUID zero) trong khóa.</item>
/// </list>
/// </summary>
public static class LeadAggregator
{
    public const string Spam = "Spam";
    public const string TestDriveType = "TestDrive";

    public static IReadOnlyList<DailyLeads> ComputeLeads(IEnumerable<LeadFact> leads, DateOnly day, bool includeDemo) =>
        InDay(leads, day, includeDemo)
            .GroupBy(l => (l.Type, Showroom: l.ShowroomId ?? AnalyticsAggregateKeys.None, Model: l.CarModelId ?? AnalyticsAggregateKeys.None, l.IsDemo))
            .OrderBy(g => g.Key.Type, StringComparer.Ordinal).ThenBy(g => g.Key.Showroom).ThenBy(g => g.Key.Model).ThenBy(g => g.Key.IsDemo)
            .Select(g => new DailyLeads
            {
                Day = day, LeadType = g.Key.Type, ShowroomId = g.Key.Showroom, CarModelId = g.Key.Model, IsDemo = g.Key.IsDemo, Count = g.Count(),
            })
            .ToList();

    public static IReadOnlyList<DailyTestDrives> ComputeTestDrives(IEnumerable<LeadFact> leads, DateOnly day, bool includeDemo) =>
        InDay(leads, day, includeDemo)
            .Where(l => l.Type == TestDriveType)
            .GroupBy(l => (l.Status, Showroom: l.ShowroomId ?? AnalyticsAggregateKeys.None, Model: l.CarModelId ?? AnalyticsAggregateKeys.None, l.IsDemo))
            .OrderBy(g => g.Key.Status, StringComparer.Ordinal).ThenBy(g => g.Key.Showroom).ThenBy(g => g.Key.Model).ThenBy(g => g.Key.IsDemo)
            .Select(g => new DailyTestDrives
            {
                Day = day, Status = g.Key.Status, ShowroomId = g.Key.Showroom, CarModelId = g.Key.Model, IsDemo = g.Key.IsDemo, Count = g.Count(),
            })
            .ToList();

    private static IEnumerable<LeadFact> InDay(IEnumerable<LeadFact> leads, DateOnly day, bool includeDemo) =>
        leads.Where(l => l.Status != Spam
            && (includeDemo || !l.IsDemo)
            && AnalyticsTime.DayOf(TrafficAggregator.AsUtc(l.CreatedAtUtc)) == day);
}
