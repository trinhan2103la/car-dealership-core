using System;
using System.Collections.Generic;
using System.Linq;

namespace CarDealership.CoreService.Analytics;

/// <summary>Car_Detail_View của một CarModel trong một ngày: <c>ana_daily_car_views.views</c> và <c>unique_viewers</c>.</summary>
public readonly record struct CarViewResult(Guid CarModelId, int Views, int UniqueViewers);

/// <summary>
/// Hàm thuần khử trùng lặp Car_Detail_View (Req 19.5): với mỗi <c>(visitor, car_model)</c>, một <c>car_detail_view</c> chỉ được
/// tính khi cách <c>car_detail_view</c> ĐÃ ĐƯỢC TÍNH gần nhất của cùng cặp đó HƠN 30:00 (đúng 30:00 chưa tính). Event bị bỏ
/// vì trùng không dời mốc, nên chèn thêm bản sao trong 30 phút sau một view đã tính không đổi số đếm. View được tính vào ngày
/// của chính event đó. Mốc có thể thuộc ngày trước, vì vậy người gọi truyền cả event của <see cref="LookbackDays"/> ngày
/// trước <c>D</c>; chuỗi mốc bắt đầu từ event sớm nhất được truyền vào (cùng cửa sổ thì cùng kết quả, nên chạy lại là idempotent).
/// Event không có CarModel hoặc không phải <c>car_detail_view</c> bị bỏ qua. Kết quả sắp theo CarModelId, bỏ model có 0 view.
/// </summary>
public static class CarViewAggregator
{
    public static readonly TimeSpan DedupeGap = TimeSpan.FromMinutes(30);

    /// <summary>Số ngày lịch trước <c>D</c> mà job nạp thêm để tìm mốc đã đếm.</summary>
    public const int LookbackDays = 1;

    public static IReadOnlyList<CarViewResult> Compute(IEnumerable<AnalyticsEvent> events, DateOnly day)
    {
        var dayStart = AnalyticsTime.StartOfDayUtc(day);
        var dayEnd = AnalyticsTime.StartOfDayUtc(day.AddDays(1));

        var counted = Counted(events).Where(c => c.At >= dayStart && c.At < dayEnd).ToList();

        return counted
            .GroupBy(c => c.CarModelId)
            .OrderBy(g => g.Key)
            .Select(g => new CarViewResult(g.Key, g.Count(), g.Select(c => c.VisitorId).Distinct().Count()))
            .ToList();
    }

    /// <summary>Mọi view được tính trong tập event truyền vào (mọi ngày), theo thứ tự <c>(visitor, car_model, client_at, id)</c>.</summary>
    public static IReadOnlyList<(Guid VisitorId, Guid CarModelId, DateTime At)> Counted(IEnumerable<AnalyticsEvent> events)
    {
        var ordered = events
            .Where(e => e.Type == AnalyticsEvent.CarDetailView && e.CarModelId.HasValue)
            .Select(e => (e.VisitorId, CarModelId: e.CarModelId!.Value, At: TrafficAggregator.AsUtc(e.ClientAt), e.Id))
            .OrderBy(e => e.VisitorId)
            .ThenBy(e => e.CarModelId)
            .ThenBy(e => e.At)
            .ThenBy(e => e.Id);

        var result = new List<(Guid, Guid, DateTime)>();
        (Guid Visitor, Guid Model)? key = null;
        DateTime lastCounted = default;
        foreach (var (visitorId, carModelId, at, _) in ordered)
        {
            var sameKey = key is { } k && k.Visitor == visitorId && k.Model == carModelId;
            if (!sameKey || at - lastCounted > DedupeGap)
            {
                result.Add((visitorId, carModelId, at));
                lastCounted = at;
            }

            key = (visitorId, carModelId);
        }

        return result;
    }
}
