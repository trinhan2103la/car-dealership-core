using System;
using System.Collections.Generic;
using System.Linq;

namespace CarDealership.CoreService.Analytics;

/// <summary>
/// Ghép các hàm thuần (<see cref="TrafficAggregator"/>, <see cref="CarViewAggregator"/>, <see cref="LeadAggregator"/>) thành
/// kết quả của MỘT ngày. Event được tách theo <c>is_demo</c> trước khi tính (hai nhóm không ảnh hưởng nhau); Lead luôn giữ cả
/// Demo_Data và tách bằng khóa <c>is_demo</c> để dashboard lọc (task 8.12). Ngày không có traffic/xem xe thì không có dòng.
/// Cùng đầu vào thì cùng kết quả, nên chạy lại ngày đó là idempotent (Req 19.6).
/// </summary>
public static class DayAggregator
{
    public static AggregationDayResult Compute(AggregationDayInputs inputs, DateOnly day)
    {
        var traffic = new List<DailyTraffic>();
        var carViews = new List<DailyCarViews>();

        foreach (var group in inputs.Events.GroupBy(e => e.IsDemo).OrderBy(g => g.Key))
        {
            var events = group.ToList();
            var t = TrafficAggregator.Compute(events, day);
            if (t.Visits > 0 || t.PageViews > 0)
            {
                traffic.Add(new DailyTraffic
                {
                    Day = day, IsDemo = group.Key, Visits = t.Visits, UniqueVisitors = t.UniqueVisitors, PageViews = t.PageViews,
                });
            }

            carViews.AddRange(CarViewAggregator.Compute(events, day).Select(v => new DailyCarViews
            {
                Day = day, CarModelId = v.CarModelId, IsDemo = group.Key, Views = v.Views, UniqueViewers = v.UniqueViewers,
            }));
        }

        return new AggregationDayResult(
            traffic,
            carViews,
            LeadAggregator.ComputeLeads(inputs.Leads, day, includeDemo: true),
            LeadAggregator.ComputeTestDrives(inputs.Leads, day, includeDemo: true));
    }
}
