using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Shouldly;
using Xunit;

namespace CarDealership.CoreService.Analytics;

/// <summary>Task 8.11 (Req 19.4, 19.7): <see cref="TrafficAggregator"/>, biên 30:00/30:01 và qua nửa đêm giờ VN.</summary>
public class TrafficAggregatorTests
{
    private static readonly DateOnly D = new(2026, 12, 1);
    private static readonly DateOnly DayBefore = new(2026, 11, 30);

    private static readonly Guid A = Guid.Parse("00000000-0000-0000-0000-00000000000a");
    private static readonly Guid B = Guid.Parse("00000000-0000-0000-0000-00000000000b");

    private static long _id;

    /// <summary>Thời điểm giờ VN <c>yyyy-MM-dd HH:mm:ss[.fff]</c> → UTC.</summary>
    internal static DateTime Vn(string local) =>
        DateTime.SpecifyKind(
            DateTime.Parse(local, CultureInfo.InvariantCulture, DateTimeStyles.None) - AnalyticsTime.LocalOffset,
            DateTimeKind.Utc);

    internal static AnalyticsEvent View(Guid visitor, string vnTime, string type = AnalyticsEvent.PageView, long? id = null) =>
        Make(visitor, Vn(vnTime), type, id ?? ++_id);

    /// <summary><c>Entity&lt;long&gt;.Id</c> có setter protected (EF/DB cấp); test gán bằng reflection.</summary>
    internal static AnalyticsEvent Make(Guid visitor, DateTime clientAtUtc, string type, long id, Guid? carModelId = null)
    {
        var e = new AnalyticsEvent
        {
            Type = type, VisitorId = visitor, Path = "/", CarModelId = carModelId, ClientAt = clientAtUtc, ReceivedAt = clientAtUtc, Device = "desktop",
        };
        typeof(Volo.Abp.Domain.Entities.Entity<long>).GetProperty(nameof(AnalyticsEvent.Id))!.SetValue(e, id);
        return e;
    }

    private static TrafficResult Compute(DateOnly day, params AnalyticsEvent[] events) => TrafficAggregator.Compute(events, day);

    [Fact]
    public void No_events_gives_zero()
    {
        Compute(D).ShouldBe(new TrafficResult(0, 0, 0));
    }

    [Fact]
    public void Gap_of_exactly_30_00_is_the_same_visit()
    {
        Compute(D, View(A, "2026-12-01 10:00:00"), View(A, "2026-12-01 10:30:00")).ShouldBe(new TrafficResult(1, 1, 2));
    }

    [Fact]
    public void Gap_of_30_01_starts_a_new_visit()
    {
        Compute(D, View(A, "2026-12-01 10:00:00"), View(A, "2026-12-01 10:30:01")).ShouldBe(new TrafficResult(2, 1, 2));
    }

    [Fact]
    public void Gap_of_30_00_and_one_millisecond_starts_a_new_visit()
    {
        Compute(D, View(A, "2026-12-01 10:00:00.000"), View(A, "2026-12-01 10:30:00.001")).Visits.ShouldBe(2);
    }

    [Fact]
    public void Gap_is_measured_between_adjacent_page_views_so_a_long_chain_stays_one_visit()
    {
        Compute(D,
                View(A, "2026-12-01 09:00:00"), View(A, "2026-12-01 09:25:00"), View(A, "2026-12-01 09:50:00"), View(A, "2026-12-01 10:15:00"))
            .ShouldBe(new TrafficResult(1, 1, 4));
    }

    [Fact]
    public void One_visitor_with_several_visits_counts_one_unique_visitor()
    {
        Compute(D, View(A, "2026-12-01 08:00:00"), View(A, "2026-12-01 12:00:00"), View(A, "2026-12-01 20:00:00"))
            .ShouldBe(new TrafficResult(3, 1, 3));
    }

    [Fact]
    public void Visitors_are_counted_independently()
    {
        Compute(D, View(A, "2026-12-01 10:00:00"), View(B, "2026-12-01 10:10:00"), View(A, "2026-12-01 10:20:00"))
            .ShouldBe(new TrafficResult(2, 2, 3));
    }

    [Fact]
    public void Visit_from_23_50_to_00_10_belongs_to_the_day_of_its_first_page_view_only()
    {
        var events = new[] { View(A, "2026-11-30 23:50:00"), View(A, "2026-12-01 00:10:00") };

        TrafficAggregator.Compute(events, DayBefore).ShouldBe(new TrafficResult(1, 1, 1));
        TrafficAggregator.Compute(events, D).ShouldBe(new TrafficResult(0, 0, 1));
    }

    [Fact]
    public void Page_view_exactly_30_00_before_midnight_still_continues_the_previous_days_visit()
    {
        Compute(D, View(A, "2026-11-30 23:30:00"), View(A, "2026-12-01 00:00:00")).ShouldBe(new TrafficResult(0, 0, 1));
    }

    [Fact]
    public void Page_view_30_01_before_midnight_does_not_continue_so_a_new_visit_starts_in_the_day()
    {
        Compute(D, View(A, "2026-11-30 23:29:59"), View(A, "2026-12-01 00:00:00")).ShouldBe(new TrafficResult(1, 1, 1));
    }

    [Fact]
    public void Page_views_before_the_30_minute_lookback_are_ignored()
    {
        Compute(D, View(A, "2026-11-30 22:00:00"), View(A, "2026-12-01 09:00:00")).ShouldBe(new TrafficResult(1, 1, 1));
    }

    [Fact]
    public void Visitor_with_only_the_continuation_of_yesterdays_visit_is_not_a_unique_visitor_today()
    {
        // Giữ bất biến Unique ≤ Visit ≤ PageView: nếu đếm A là Unique của hôm nay thì Unique (1) > Visit (0).
        var result = Compute(D, View(A, "2026-11-30 23:50:00"), View(A, "2026-12-01 00:10:00"), View(B, "2026-12-01 09:00:00"));

        result.ShouldBe(new TrafficResult(1, 1, 2));
        result.UniqueVisitors.ShouldBeLessThanOrEqualTo(result.Visits);
        result.Visits.ShouldBeLessThanOrEqualTo(result.PageViews);
    }

    [Fact]
    public void Day_end_is_exclusive_and_a_page_view_at_next_midnight_belongs_to_the_next_day()
    {
        var events = new[] { View(A, "2026-12-01 23:59:59"), View(A, "2026-12-02 00:00:00") };

        Compute(D, events).ShouldBe(new TrafficResult(1, 1, 1));
        TrafficAggregator.Compute(events, new DateOnly(2026, 12, 2)).ShouldBe(new TrafficResult(0, 0, 1));
    }

    [Fact]
    public void Events_that_are_not_page_views_are_ignored()
    {
        Compute(D, View(A, "2026-12-01 10:00:00", AnalyticsEvent.CarDetailView), View(B, "2026-12-01 10:00:00")).ShouldBe(new TrafficResult(1, 1, 1));
    }

    [Fact]
    public void Result_does_not_depend_on_input_order_and_equal_timestamps_are_one_visit()
    {
        var events = new List<AnalyticsEvent>
        {
            View(A, "2026-12-01 10:40:00", id: 3), View(A, "2026-12-01 10:00:00", id: 2), View(A, "2026-12-01 10:00:00", id: 1), View(B, "2026-12-01 09:00:00", id: 4),
        };
        var forward = TrafficAggregator.Compute(events, D);
        var reversed = TrafficAggregator.Compute(Enumerable.Reverse(events), D);

        forward.ShouldBe(new TrafficResult(3, 2, 4));
        reversed.ShouldBe(forward);
    }
}
