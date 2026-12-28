using System;
using System.Collections.Generic;
using System.Linq;
using FsCheck;
using FsCheck.Fluent;
using Xunit;
using Check = FsCheck.Check;

namespace CarDealership.CoreService.Analytics;

/// <summary>
/// Property 25 (task 8.14, Req 19.2, 19.4): số Visit, Unique_Visitor và Page_View của <see cref="TrafficAggregator"/> khớp một mô hình
/// tham chiếu duyệt tuyến tính đơn giản, trên dữ liệu nhiều visitor quanh nửa đêm với khoảng cách hay rơi đúng biên 30:00 / 30:01.
/// </summary>
public class TrafficAggregatorProperties
{
    private static readonly DateOnly D = new(2026, 12, 1);
    private static readonly DateTime Midnight = AnalyticsTime.StartOfDayUtc(D);

    private static Config Runs(int n) => Config.QuickThrowOnFailure.WithMaxTest(n);

    /// <summary>Các khoảng cách (giây) giữa hai Page_View liền kề, tập trung quanh biên 30 phút.</summary>
    private static readonly Gen<int> Gap = Gen.Elements(0, 1, 59, 600, 1799, 1800, 1801, 1802, 3600, 7200);

    /// <summary>Một visitor: thời điểm bắt đầu (giây so với 00:00 giờ VN của D, quanh nửa đêm hai phía) và chuỗi khoảng cách.</summary>
    private static readonly Gen<int[]> VisitorTimeline =
        from start in Gen.Elements(-7200, -3600, -1900, -1800, -1801, -600, -1, 0, 1, 600, 3600, 80000, 86399, 86400)
        from count in Gen.Choose(0, 8)
        from gaps in Gap.ArrayOf(count)
        select gaps.Aggregate(new List<int> { start }, (list, g) => { list.Add(list[^1] + g); return list; }).ToArray();

    private static readonly Arbitrary<int[][]> Timelines =
        (from n in Gen.Choose(1, 4) from t in VisitorTimeline.ArrayOf(n) select t).ToArbitrary();

    private static List<AnalyticsEvent> Build(int[][] timelines)
    {
        var events = new List<AnalyticsEvent>();
        long id = 0;
        for (var v = 0; v < timelines.Length; v++)
        {
            var visitor = new Guid(v + 1, 0, 0, new byte[8]);
            foreach (var seconds in timelines[v])
            {
                events.Add(TrafficAggregatorTests.Make(visitor, Midnight.AddSeconds(seconds), AnalyticsEvent.PageView, ++id));
            }
        }

        return events;
    }

    /// <summary>Mô hình tham chiếu: duyệt từng visitor theo thứ tự thời gian, không cắt cửa sổ, ghi lại thời điểm bắt đầu mọi Visit.</summary>
    private static TrafficResult Reference(List<AnalyticsEvent> events)
    {
        var start = Midnight;
        var end = Midnight.AddDays(1);
        var visits = 0;
        var visitors = new HashSet<Guid>();
        foreach (var group in events.GroupBy(e => e.VisitorId))
        {
            DateTime? previous = null;
            foreach (var e in group.OrderBy(e => e.ClientAt).ThenBy(e => e.Id))
            {
                var newVisit = previous is null || (e.ClientAt - previous.Value).TotalSeconds > 1800;
                if (newVisit && e.ClientAt >= start && e.ClientAt < end)
                {
                    visits++;
                    visitors.Add(e.VisitorId);
                }

                previous = e.ClientAt;
            }
        }

        var pageViews = events.Count(e => e.ClientAt >= start && e.ClientAt < end);
        return new TrafficResult(visits, visitors.Count, pageViews);
    }

    [Fact]
    public void Visit_unique_visitor_and_page_view_counts_match_the_linear_reference_model()
    {
        Check.One(Runs(500), Prop.ForAll(Timelines, timelines =>
        {
            var events = Build(timelines);
            return TrafficAggregator.Compute(events, D) == Reference(events);
        }));
    }

    [Fact]
    public void Result_is_the_same_for_any_input_order()
    {
        Check.One(Runs(300), Prop.ForAll(Timelines, timelines =>
        {
            var events = Build(timelines);
            return TrafficAggregator.Compute(events, D) == TrafficAggregator.Compute(Enumerable.Reverse(events), D);
        }));
    }
}
