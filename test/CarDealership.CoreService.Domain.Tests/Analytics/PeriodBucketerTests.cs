using System;
using System.Collections.Generic;
using System.Linq;
using Shouldly;
using Xunit;

namespace CarDealership.CoreService.Analytics;

/// <summary>Task 8.21 (Req 19.8, 20.4): kỳ ngày/tuần/tháng theo lịch VN, tuần thứ Hai đến Chủ nhật, cắt theo khoảng đã chọn.</summary>
public class PeriodBucketerTests
{
    private static DayMetrics Visits(long n) => DayMetrics.Zero with { Visits = n, PageViews = n * 2 };

    [Theory]
    [InlineData(2026, 12, 1, 2026, 11, 30)] // thứ Ba -> thứ Hai 30/11
    [InlineData(2026, 11, 30, 2026, 11, 30)] // thứ Hai
    [InlineData(2026, 12, 6, 2026, 11, 30)] // Chủ nhật vẫn thuộc tuần bắt đầu thứ Hai
    [InlineData(2027, 1, 1, 2026, 12, 28)] // tuần cắt qua năm
    [InlineData(2024, 3, 1, 2024, 2, 26)] // năm nhuận
    public void Week_starts_on_Monday(int y, int m, int d, int sy, int sm, int sd)
    {
        PeriodBucketer.StartOf(new DateOnly(y, m, d), DashboardGranularity.Week).ShouldBe(new DateOnly(sy, sm, sd));
        PeriodBucketer.EndOf(new DateOnly(y, m, d), DashboardGranularity.Week).ShouldBe(new DateOnly(sy, sm, sd).AddDays(6));
    }

    [Theory]
    [InlineData(2026, 12, 15, 2026, 12, 1, 2026, 12, 31)]
    [InlineData(2024, 2, 10, 2024, 2, 1, 2024, 2, 29)]
    [InlineData(2025, 2, 10, 2025, 2, 1, 2025, 2, 28)]
    public void Month_is_the_calendar_month(int y, int m, int d, int sy, int sm, int sd, int ey, int em, int ed)
    {
        PeriodBucketer.StartOf(new DateOnly(y, m, d), DashboardGranularity.Month).ShouldBe(new DateOnly(sy, sm, sd));
        PeriodBucketer.EndOf(new DateOnly(y, m, d), DashboardGranularity.Month).ShouldBe(new DateOnly(ey, em, ed));
    }

    [Fact]
    public void Week_spanning_a_year_boundary_is_one_bucket_summing_both_years()
    {
        var perDay = new Dictionary<DateOnly, DayMetrics>
        {
            [new DateOnly(2026, 12, 30)] = Visits(3),
            [new DateOnly(2026, 12, 31)] = Visits(4),
            [new DateOnly(2027, 1, 1)] = Visits(5),
            [new DateOnly(2027, 1, 4)] = Visits(100), // thứ Hai tuần sau
        };
        var buckets = PeriodBucketer.Bucketize(new DateOnly(2026, 12, 28), new DateOnly(2027, 1, 10), DashboardGranularity.Week, perDay);
        buckets.Select(b => (b.Start, b.End, b.Metrics.Visits)).ShouldBe(new[]
        {
            (new DateOnly(2026, 12, 28), new DateOnly(2027, 1, 3), 12L),
            (new DateOnly(2027, 1, 4), new DateOnly(2027, 1, 10), 100L),
        });
    }

    [Fact]
    public void First_and_last_buckets_are_clipped_to_the_range()
    {
        // 03/12/2026 (thứ Năm) .. 10/12/2026 (thứ Năm): tuần 30/11-06/12 chỉ lấy 03-06, tuần 07-13/12 chỉ lấy 07-10.
        var perDay = Enumerable.Range(1, 12).ToDictionary(d => new DateOnly(2026, 12, d), _ => Visits(1));
        var buckets = PeriodBucketer.Bucketize(new DateOnly(2026, 12, 3), new DateOnly(2026, 12, 10), DashboardGranularity.Week, perDay);
        buckets.Count.ShouldBe(2);
        buckets[0].Start.ShouldBe(new DateOnly(2026, 12, 3));
        buckets[0].End.ShouldBe(new DateOnly(2026, 12, 6));
        buckets[0].Metrics.Visits.ShouldBe(4);
        buckets[1].Start.ShouldBe(new DateOnly(2026, 12, 7));
        buckets[1].End.ShouldBe(new DateOnly(2026, 12, 10));
        buckets[1].Metrics.Visits.ShouldBe(4);
    }

    [Fact]
    public void Month_buckets_cover_year_end_and_include_empty_months()
    {
        var perDay = new Dictionary<DateOnly, DayMetrics>
        {
            [new DateOnly(2026, 11, 30)] = Visits(2),
            [new DateOnly(2027, 1, 31)] = Visits(7),
        };
        var buckets = PeriodBucketer.Bucketize(new DateOnly(2026, 11, 30), new DateOnly(2027, 1, 31), DashboardGranularity.Month, perDay);
        buckets.Select(b => (b.Start.ToString("yyyy-MM-dd"), b.End.ToString("yyyy-MM-dd"), b.Metrics.Visits)).ShouldBe(new[]
        {
            ("2026-11-30", "2026-11-30", 2L),
            ("2026-12-01", "2026-12-31", 0L),
            ("2027-01-01", "2027-01-31", 7L),
        });
    }

    [Fact]
    public void Day_granularity_gives_one_bucket_per_day_with_zero_for_missing_days()
    {
        var perDay = new Dictionary<DateOnly, DayMetrics> { [new DateOnly(2026, 12, 2)] = Visits(9) };
        var buckets = PeriodBucketer.Bucketize(new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 3), DashboardGranularity.Day, perDay);
        buckets.Select(b => b.Metrics.Visits).ShouldBe(new[] { 0L, 9L, 0L });
        buckets.ShouldAllBe(b => b.DayCount == 1);
    }

    [Fact]
    public void A_single_day_range_is_one_bucket_for_every_granularity()
    {
        foreach (var g in Enum.GetValues<DashboardGranularity>())
        {
            var buckets = PeriodBucketer.Bucketize(new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 1), g, new Dictionary<DateOnly, DayMetrics>());
            buckets.Count.ShouldBe(1);
            buckets[0].DayCount.ShouldBe(1);
        }
    }

    [Fact]
    public void Range_ending_before_it_starts_is_rejected()
    {
        Should.Throw<ArgumentException>(() => PeriodBucketer.Bucketize(
            new DateOnly(2026, 12, 2), new DateOnly(2026, 12, 1), DashboardGranularity.Day, new Dictionary<DateOnly, DayMetrics>()));
    }

    [Theory]
    [InlineData(2026, 12, 1, 90, true)] // chính hôm nay
    [InlineData(2026, 9, 3, 90, true)] // hôm nay - 89: ngày cũ nhất còn raw
    [InlineData(2026, 9, 2, 90, false)] // hôm nay - 90: đã bị xóa
    public void Raw_is_available_for_today_and_the_89_days_before(int y, int m, int d, int retention, bool expected)
    {
        PeriodBucketer.IsRawAvailable(new DateOnly(y, m, d), new DateOnly(2026, 12, 1), retention).ShouldBe(expected);
    }
}
