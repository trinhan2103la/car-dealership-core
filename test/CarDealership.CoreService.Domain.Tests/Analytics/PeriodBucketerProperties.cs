using System;
using System.Collections.Generic;
using System.Linq;
using FsCheck;
using FsCheck.Fluent;
using Xunit;
using Check = FsCheck.Check;

namespace CarDealership.CoreService.Analytics;

/// <summary>
/// Property 28 (task 8.23, Req 19.8, 20.4): với mọi dãy Daily_Aggregate (kể cả qua ranh giới năm, năm nhuận) và mọi độ chi tiết,
/// chỉ số của mỗi tuần/tháng bằng tổng các ngày của kỳ đó, tổng mọi kỳ bằng tổng mọi ngày, và mỗi ngày thuộc đúng một tuần và
/// một tháng (các kỳ rời nhau, liền nhau, phủ kín khoảng).
/// </summary>
public class PeriodBucketerProperties
{
    private static Config Runs(int n) => Config.QuickThrowOnFailure.WithMaxTest(n);

    private sealed record Scenario(DateOnly From, DateOnly To, DashboardGranularity Granularity, Dictionary<DateOnly, DayMetrics> PerDay);

    private static readonly Gen<DayMetrics> OneDay =
        from a in Gen.Choose(0, 5000)
        from b in Gen.Choose(0, 5000)
        from c in Gen.Choose(0, 5000)
        from d in Gen.Choose(0, 500)
        from e in Gen.Choose(0, 500)
        from f in Gen.Choose(0, 500)
        from g in Gen.Choose(0, 50)
        from h in Gen.Choose(0, 50)
        from i in Gen.Choose(0, 50)
        from j in Gen.Choose(0, 50)
        from k in Gen.Choose(0, 50)
        select new DayMetrics(a, b, c, d, e, f, g, h, i, j, k);

    private static readonly Arbitrary<Scenario> Scenarios =
        (from startOffset in Gen.Choose(0, 1500) // 2025-01-01 .. ~2029-02: qua nhiều ranh giới năm và 29/02/2028
         from length in Gen.Frequency(
             (4, Gen.Choose(1, 40)),
             (2, Gen.Choose(1, 366)),
             (1, Gen.Elements(1, 7, 8, 28, 29, 31, 365, 366)))
         from granularity in Gen.Elements(DashboardGranularity.Day, DashboardGranularity.Week, DashboardGranularity.Month)
         from days in OneDay.ArrayOf(length)
         from missing in Gen.Choose(0, 3) // thỉnh thoảng bỏ ngày để kiểm "ngày thiếu = 0"
         let start = new DateOnly(2025, 1, 1).AddDays(startOffset)
         let end = start.AddDays(length - 1)
         let perDay = days.Select((m, i) => (Day: start.AddDays(i), Metrics: m))
             .Where((x, i) => missing == 0 || i % (missing + 1) != 0)
             .ToDictionary(x => x.Day, x => x.Metrics)
         select new Scenario(start, end, granularity, perDay)).ToArbitrary();

    private static DayMetrics Sum(IEnumerable<DayMetrics> items) => items.Aggregate(DayMetrics.Zero, (s, m) => s.Plus(m));

    [Fact]
    public void Each_bucket_equals_the_sum_of_its_days_and_the_total_equals_the_sum_of_all_days()
    {
        Check.One(Runs(300), Prop.ForAll(Scenarios, s =>
        {
            var buckets = PeriodBucketer.Bucketize(s.From, s.To, s.Granularity, s.PerDay);
            foreach (var b in buckets)
            {
                var expected = Sum(Enumerable.Range(0, b.DayCount).Select(i => b.Start.AddDays(i))
                    .Select(d => s.PerDay.TryGetValue(d, out var m) ? m : DayMetrics.Zero));
                if (b.Metrics != expected)
                {
                    return false;
                }
            }
            return Sum(buckets.Select(b => b.Metrics)) == Sum(s.PerDay.Values);
        }));
    }

    [Fact]
    public void Every_day_belongs_to_exactly_one_bucket_and_buckets_tile_the_range()
    {
        Check.One(Runs(300), Prop.ForAll(Scenarios, s =>
        {
            var buckets = PeriodBucketer.Bucketize(s.From, s.To, s.Granularity, s.PerDay);
            var tiled = buckets.First().Start == s.From
                && buckets.Last().End == s.To
                && buckets.Zip(buckets.Skip(1)).All(p => p.Second.Start == p.First.End.AddDays(1))
                && buckets.All(b => b.Start <= b.End);
            var daysCovered = buckets.Sum(b => b.DayCount) == s.To.DayNumber - s.From.DayNumber + 1;
            // Mỗi ngày rơi vào đúng một kỳ theo định nghĩa lịch (StartOf), không phụ thuộc cách duyệt của Bucketize.
            var perDayOwner = Enumerable.Range(0, s.To.DayNumber - s.From.DayNumber + 1)
                .Select(i => s.From.AddDays(i))
                .All(d => buckets.Count(b => b.Start <= d && d <= b.End) == 1
                    && buckets.Single(b => b.Start <= d && d <= b.End) is var owner
                    && (owner.Start == s.From || owner.Start == PeriodBucketer.StartOf(d, s.Granularity)));
            return tiled && daysCovered && perDayOwner;
        }));
    }

    [Fact]
    public void Week_buckets_run_Monday_to_Sunday_and_month_buckets_stay_inside_one_calendar_month()
    {
        Check.One(Runs(300), Prop.ForAll(Scenarios, s =>
        {
            var buckets = PeriodBucketer.Bucketize(s.From, s.To, s.Granularity, s.PerDay);
            return buckets.All(b => s.Granularity switch
            {
                DashboardGranularity.Day => b.Start == b.End,
                DashboardGranularity.Week =>
                    (b.Start == s.From || b.Start.DayOfWeek == DayOfWeek.Monday)
                    && (b.End == s.To || b.End.DayOfWeek == DayOfWeek.Sunday)
                    && b.DayCount <= 7
                    && PeriodBucketer.StartOf(b.Start, DashboardGranularity.Week) == PeriodBucketer.StartOf(b.End, DashboardGranularity.Week),
                _ =>
                    b.Start.Year == b.End.Year && b.Start.Month == b.End.Month
                    && (b.Start == s.From || b.Start.Day == 1)
                    && (b.End == s.To || b.End.AddDays(1).Day == 1),
            });
        }));
    }
}
