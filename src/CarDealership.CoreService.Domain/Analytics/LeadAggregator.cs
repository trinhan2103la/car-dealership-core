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
/// Đếm Lead và Test_Drive theo NGÀY TẠO Lead (giờ VN, Req 19.2, 19.3, 25.13); Lead <c>Spam</c> bị loại; <c>includeDemo = false</c> loại Demo_Data, <c>true</c> giữ và tách bằng khóa <c>is_demo</c>.
/// Showroom hoặc CarModel không có được thay bằng <see cref="AnalyticsAggregateKeys.None"/> trong khóa.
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
