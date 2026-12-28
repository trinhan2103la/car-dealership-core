using System;
using System.Collections.Generic;
using System.Linq;
using Shouldly;
using Xunit;

namespace CarDealership.CoreService.Analytics;

/// <summary>Task 8.12 (Req 19.5): khử trùng lặp Car_Detail_View theo (visitor, car_model), mốc có thể ở ngày trước.</summary>
public class CarViewAggregatorTests
{
    private static readonly DateOnly D = new(2026, 12, 1);
    private static readonly Guid A = Guid.Parse("00000000-0000-0000-0000-00000000000a");
    private static readonly Guid B = Guid.Parse("00000000-0000-0000-0000-00000000000b");
    private static readonly Guid Camry = Guid.Parse("00000000-0000-0000-0000-0000000000c1");
    private static readonly Guid Vios = Guid.Parse("00000000-0000-0000-0000-0000000000c2");

    private static long _id;

    private static AnalyticsEvent Detail(Guid visitor, Guid model, string vnTime) =>
        TrafficAggregatorTests.Make(visitor, TrafficAggregatorTests.Vn(vnTime), AnalyticsEvent.CarDetailView, ++_id, model);

    private static IReadOnlyList<CarViewResult> Compute(DateOnly day, params AnalyticsEvent[] events) => CarViewAggregator.Compute(events, day);

    [Fact]
    public void Second_view_exactly_30_00_after_the_counted_one_is_not_counted()
    {
        Compute(D, Detail(A, Camry, "2026-12-01 10:00:00"), Detail(A, Camry, "2026-12-01 10:30:00"))
            .ShouldBe(new[] { new CarViewResult(Camry, 1, 1) });
    }

    [Fact]
    public void Second_view_30_01_after_the_counted_one_is_counted()
    {
        Compute(D, Detail(A, Camry, "2026-12-01 10:00:00"), Detail(A, Camry, "2026-12-01 10:30:01"))
            .ShouldBe(new[] { new CarViewResult(Camry, 2, 1) });
    }

    [Fact]
    public void Dropped_duplicates_do_not_move_the_marker_so_it_is_measured_from_the_last_counted_view()
    {
        // 10:00 tính; 10:20 bỏ (mốc vẫn 10:00); 10:40 cách mốc 40 phút nên tính; 11:00 cách mốc mới 20 phút nên bỏ.
        Compute(D,
                Detail(A, Camry, "2026-12-01 10:00:00"), Detail(A, Camry, "2026-12-01 10:20:00"),
                Detail(A, Camry, "2026-12-01 10:40:00"), Detail(A, Camry, "2026-12-01 11:00:00"))
            .ShouldBe(new[] { new CarViewResult(Camry, 2, 1) });
    }

    [Fact]
    public void Different_car_models_and_different_visitors_are_deduplicated_independently()
    {
        var result = Compute(D,
            Detail(A, Camry, "2026-12-01 10:00:00"), Detail(A, Vios, "2026-12-01 10:05:00"),
            Detail(B, Camry, "2026-12-01 10:10:00"), Detail(A, Camry, "2026-12-01 10:15:00"));

        result.ShouldBe(new[] { new CarViewResult(Camry, 2, 2), new CarViewResult(Vios, 1, 1) });
    }

    [Fact]
    public void Marker_from_the_previous_day_suppresses_a_view_shortly_after_midnight()
    {
        var events = new[] { Detail(A, Camry, "2026-11-30 23:50:00"), Detail(A, Camry, "2026-12-01 00:10:00") };

        Compute(D, events).ShouldBeEmpty();
        CarViewAggregator.Compute(events, new DateOnly(2026, 11, 30)).ShouldBe(new[] { new CarViewResult(Camry, 1, 1) });
    }

    [Fact]
    public void View_after_midnight_more_than_30_minutes_past_the_previous_marker_is_counted_on_its_own_day()
    {
        var events = new[] { Detail(A, Camry, "2026-11-30 23:20:00"), Detail(A, Camry, "2026-12-01 00:10:00") };

        Compute(D, events).ShouldBe(new[] { new CarViewResult(Camry, 1, 1) });
        CarViewAggregator.Compute(events, new DateOnly(2026, 11, 30)).ShouldBe(new[] { new CarViewResult(Camry, 1, 1) });
    }

    [Fact]
    public void Views_are_counted_on_the_day_of_the_counted_event_and_the_next_day_is_excluded()
    {
        var events = new[] { Detail(A, Camry, "2026-12-01 23:59:59"), Detail(A, Camry, "2026-12-02 00:40:00") };

        Compute(D, events).ShouldBe(new[] { new CarViewResult(Camry, 1, 1) });
        CarViewAggregator.Compute(events, new DateOnly(2026, 12, 2)).ShouldBe(new[] { new CarViewResult(Camry, 1, 1) });
    }

    [Fact]
    public void Unique_viewers_count_distinct_visitors_with_a_counted_view()
    {
        Compute(D,
                Detail(A, Camry, "2026-12-01 08:00:00"), Detail(A, Camry, "2026-12-01 12:00:00"), Detail(B, Camry, "2026-12-01 09:00:00"))
            .ShouldBe(new[] { new CarViewResult(Camry, 3, 2) });
    }

    [Fact]
    public void Page_views_and_car_detail_views_without_a_model_are_ignored()
    {
        var pageView = TrafficAggregatorTests.View(A, "2026-12-01 10:00:00");
        var noModel = TrafficAggregatorTests.Make(A, TrafficAggregatorTests.Vn("2026-12-01 10:00:00"), AnalyticsEvent.CarDetailView, 999);

        Compute(D, pageView, noModel).ShouldBeEmpty();
    }

    [Fact]
    public void Result_does_not_depend_on_input_order()
    {
        var events = new[]
        {
            Detail(A, Camry, "2026-12-01 10:40:00"), Detail(B, Vios, "2026-12-01 09:00:00"), Detail(A, Camry, "2026-12-01 10:00:00"),
        };

        CarViewAggregator.Compute(events, D).ShouldBe(CarViewAggregator.Compute(Enumerable.Reverse(events), D));
    }
}
