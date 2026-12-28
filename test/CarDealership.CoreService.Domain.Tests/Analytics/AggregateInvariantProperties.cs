using System;
using System.Collections.Generic;
using System.Linq;
using FsCheck;
using FsCheck.Fluent;
using Xunit;
using Check = FsCheck.Check;

namespace CarDealership.CoreService.Analytics;

/// <summary>
/// Property 26 (task 8.15, Req 19.5, 19.7): với mọi tập event của một ngày, Unique ≤ Visit ≤ PageView; tổng Car_Detail_View theo mọi
/// CarModel ≤ số <c>car_detail_view</c> thô của ngày; chèn bản sao trong 30 phút sau một view đã được tính không làm tăng số đếm.
/// </summary>
public class AggregateInvariantProperties
{
    private static readonly DateOnly D = new(2026, 12, 1);
    private static readonly DateTime Midnight = AnalyticsTime.StartOfDayUtc(D);
    private static readonly DateTime NextMidnight = Midnight.AddDays(1);
    private static readonly Guid[] Models = { new(1, 0, 0, new byte[8]), new(2, 0, 0, new byte[8]) };

    private static Config Runs(int n) => Config.QuickThrowOnFailure.WithMaxTest(n);

    /// <summary>Kiểu, visitor, mẫu xe và giây (so với 00:00 giờ VN của D); thời điểm gom thành cụm quanh các mốc 30 phút.</summary>
    private sealed record Spec(bool Detail, int Visitor, int Model, int Seconds);

    private static readonly Gen<Spec> OneSpec =
        from detail in Gen.Elements(true, false)
        from visitor in Gen.Choose(0, 2)
        from model in Gen.Choose(0, 1)
        from baseSec in Gen.Elements(-86400, -3600, -1800, -1, 0, 40000, 80000, 86399, 90000)
        from delta in Gen.Elements(0, 1, 30, 600, 1799, 1800, 1801, 3600)
        select new Spec(detail, visitor, model, baseSec + delta);

    private static readonly Arbitrary<Spec[]> Specs =
        (from n in Gen.Choose(0, 25) from s in OneSpec.ArrayOf(n) select s).ToArbitrary();

    private static List<AnalyticsEvent> Build(IEnumerable<Spec> specs)
    {
        long id = 0;
        return specs.Select(s => TrafficAggregatorTests.Make(
                new Guid(s.Visitor + 1, 0, 0, new byte[8]),
                Midnight.AddSeconds(s.Seconds),
                s.Detail ? AnalyticsEvent.CarDetailView : AnalyticsEvent.PageView,
                ++id,
                s.Detail ? Models[s.Model] : null))
            .ToList();
    }

    private static int Total(IEnumerable<CarViewResult> results) => results.Sum(r => r.Views);

    [Fact]
    public void Unique_is_at_most_visit_and_visit_is_at_most_page_view()
    {
        Check.One(Runs(500), Prop.ForAll(Specs, specs =>
        {
            var t = TrafficAggregator.Compute(Build(specs), D);
            return t.UniqueVisitors <= t.Visits && t.Visits <= t.PageViews;
        }));
    }

    [Fact]
    public void Total_car_detail_views_never_exceed_the_raw_car_detail_view_events_of_the_day()
    {
        Check.One(Runs(500), Prop.ForAll(Specs, specs =>
        {
            var events = Build(specs);
            var raw = events.Count(e => e.Type == AnalyticsEvent.CarDetailView && e.ClientAt >= Midnight && e.ClientAt < NextMidnight);
            var results = CarViewAggregator.Compute(events, D);
            return Total(results) <= raw && results.All(r => r.UniqueViewers <= r.Views && r.Views >= 1);
        }));
    }

    [Fact]
    public void A_copy_within_30_minutes_after_a_counted_view_does_not_increase_the_count()
    {
        var arb = (from specs in Specs.Generator
                   from pick in Gen.Choose(0, 1000)
                   from delay in Gen.Elements(0, 1, 60, 1799, 1800)
                   select (specs, pick, delay)).ToArbitrary();

        Check.One(Runs(500), Prop.ForAll(arb, input =>
        {
            var events = Build(input.specs);
            var counted = CarViewAggregator.Counted(events);
            if (counted.Count == 0)
            {
                return true;
            }

            var (visitor, model, at) = counted[input.pick % counted.Count];
            var before = CarViewAggregator.Compute(events, D);

            // Bản sao có id lớn hơn mọi event sẵn có nên khi cùng thời điểm vẫn đứng sau view đã tính.
            var copy = TrafficAggregatorTests.Make(visitor, at.AddSeconds(input.delay), AnalyticsEvent.CarDetailView, events.Count + 1000, model);
            var after = CarViewAggregator.Compute(events.Append(copy), D);

            return before.SequenceEqual(after);
        }));
    }
}
