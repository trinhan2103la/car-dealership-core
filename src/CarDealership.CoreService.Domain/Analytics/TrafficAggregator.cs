using System;
using System.Collections.Generic;
using System.Linq;

namespace CarDealership.CoreService.Analytics;

/// <summary>Kết quả traffic của một ngày (một giá trị <c>is_demo</c>): chỉ số của <c>ana_daily_traffic</c>.</summary>
public readonly record struct TrafficResult(int Visits, int UniqueVisitors, int PageViews);

/// <summary>
/// Hàm thuần tính traffic của một ngày <c>D</c> (Asia/Ho_Chi_Minh) từ <c>page_view</c> thô (Req 19.4, 19.7).
/// <list type="bullet">
/// <item>Lấy <c>page_view</c> có <c>client_at ∈ [D 00:00 − 30 phút, D+1 00:00)</c> giờ VN; 30 phút đầu chỉ để biết một Page_View
/// đầu ngày có tiếp nối Visit của ngày trước hay không.</item>
/// <item>Sắp theo <c>(visitor_id, client_at, id)</c>. Visit mới khi khoảng cách tới Page_View liền trước của cùng visitor
/// LỚN HƠN 30:00 (đúng 30:00 vẫn là cùng Visit, 30:01 là Visit mới).</item>
/// <item>Visit thuộc ngày của Page_View đầu tiên; chỉ Visit bắt đầu trong <c>D</c> được đếm (Visit 23:50 → 00:10 chỉ tính ngày trước).</item>
/// <item><c>PageViews</c> = số Page_View có <c>client_at</c> trong <c>D</c>. <c>UniqueVisitors</c> = số visitor có ít nhất một Visit
/// bắt đầu trong <c>D</c>, nên luôn <c>Unique ≤ Visit ≤ PageView</c> (Req 19.7); visitor chỉ có Page_View nối tiếp Visit
/// của hôm trước không được đếm là Unique của hôm nay.</item>
/// </list>
/// Hàm chỉ thấy các event được truyền vào; người gọi truyền event của <c>[D 00:00 − 30 phút, D+1 00:00)</c> (event ngoài khoảng
/// này, event không phải <c>page_view</c> bị bỏ qua). Không phân biệt <c>is_demo</c>: người gọi tách tập event theo <c>is_demo</c> trước.
/// </summary>
public static class TrafficAggregator
{
    /// <summary>Khoảng nghỉ tối đa giữa hai Page_View liền kề trong cùng một Visit.</summary>
    public static readonly TimeSpan VisitGap = TimeSpan.FromMinutes(30);

    public static TrafficResult Compute(IEnumerable<AnalyticsEvent> events, DateOnly day)
    {
        var dayStart = AnalyticsTime.StartOfDayUtc(day);
        var dayEnd = AnalyticsTime.StartOfDayUtc(day.AddDays(1));
        var windowStart = dayStart - VisitGap;

        var views = events
            .Where(e => e.Type == AnalyticsEvent.PageView)
            .Select(e => (e.VisitorId, At: AsUtc(e.ClientAt), e.Id))
            .Where(e => e.At >= windowStart && e.At < dayEnd)
            .OrderBy(e => e.VisitorId)
            .ThenBy(e => e.At)
            .ThenBy(e => e.Id)
            .ToList();

        var pageViews = views.Count(v => v.At >= dayStart);
        var visits = 0;
        var visitorsWithVisit = new HashSet<Guid>();

        Guid? current = null;
        DateTime previous = default;
        foreach (var (visitorId, at, _) in views)
        {
            var startsVisit = current != visitorId || at - previous > VisitGap;
            if (startsVisit && at >= dayStart)
            {
                visits++;
                visitorsWithVisit.Add(visitorId);
            }

            current = visitorId;
            previous = at;
        }

        return new TrafficResult(visits, visitorsWithVisit.Count, pageViews);
    }

    /// <summary><c>client_at</c> luôn là UTC trong DB; giá trị không rõ Kind coi là UTC (không đoán theo múi giờ máy).</summary>
    internal static DateTime AsUtc(DateTime value) =>
        value.Kind == DateTimeKind.Local ? value.ToUniversalTime() : DateTime.SpecifyKind(value, DateTimeKind.Utc);
}
