using System;
using System.Collections.Generic;

namespace CarDealership.CoreService.Analytics;

/// <summary>
/// Số liệu cộng được của một ngày (hoặc một kỳ) lấy từ các bảng <c>ana_daily_*</c> (Req 19.8). <see cref="UniqueVisitors"/> là
/// tổng Unique_Visitor của từng ngày: chỉ đúng cho kỳ một ngày. Kỳ tuần/tháng/khoảng phải tính lại từ raw (Req 19.8), nên
/// <see cref="Plus"/> vẫn cộng trường này nhưng dashboard KHÔNG dùng tổng đó cho kỳ nhiều ngày.
/// </summary>
public readonly record struct DayMetrics(
    long Visits,
    long UniqueVisitors,
    long PageViews,
    long CarDetailViews,
    long LeadConsultation,
    long LeadTestDrive,
    long LeadShowroomContact,
    long TestDriveRegistered,
    long TestDriveConfirmed,
    long TestDriveCompleted,
    long TestDriveCancelled)
{
    public static DayMetrics Zero => default;

    /// <summary>Tổng Lead cả 3 loại (tử số Conversion_Rate).</summary>
    public long LeadTotal => LeadConsultation + LeadTestDrive + LeadShowroomContact;

    public DayMetrics Plus(DayMetrics other) => new(
        Visits + other.Visits,
        UniqueVisitors + other.UniqueVisitors,
        PageViews + other.PageViews,
        CarDetailViews + other.CarDetailViews,
        LeadConsultation + other.LeadConsultation,
        LeadTestDrive + other.LeadTestDrive,
        LeadShowroomContact + other.LeadShowroomContact,
        TestDriveRegistered + other.TestDriveRegistered,
        TestDriveConfirmed + other.TestDriveConfirmed,
        TestDriveCompleted + other.TestDriveCompleted,
        TestDriveCancelled + other.TestDriveCancelled);
}

/// <summary>Một kỳ của dashboard, đã cắt theo khoảng người dùng chọn. <see cref="Start"/> và <see cref="End"/> đều gồm.</summary>
public sealed record PeriodBucket(DateOnly Start, DateOnly End, DayMetrics Metrics)
{
    public int DayCount => End.DayNumber - Start.DayNumber + 1;
}

/// <summary>
/// Chia khoảng ngày thành các kỳ ngày/tuần/tháng theo lịch Asia/Ho_Chi_Minh (Req 19.8, 20.4) và cộng Daily_Aggregate vào từng
/// kỳ. Hàm thuần, không phụ thuộc DB. Tuần chạy từ thứ Hai đến Chủ nhật; tháng theo lịch. Kỳ đầu và kỳ cuối bị cắt theo khoảng
/// đã chọn (tuần/tháng chỉ cộng các ngày nằm trong khoảng). Mỗi ngày trong khoảng thuộc đúng một kỳ.
/// </summary>
public static class PeriodBucketer
{
    /// <summary>Ngày đầu của kỳ chứa <paramref name="day"/>: chính nó (ngày), thứ Hai của tuần (tuần) hoặc mùng 1 (tháng).</summary>
    public static DateOnly StartOf(DateOnly day, DashboardGranularity granularity) => granularity switch
    {
        DashboardGranularity.Day => day,
        DashboardGranularity.Week => day.AddDays(-(((int)day.DayOfWeek + 6) % 7)),
        DashboardGranularity.Month => new DateOnly(day.Year, day.Month, 1),
        _ => throw new ArgumentOutOfRangeException(nameof(granularity)),
    };

    /// <summary>Ngày cuối (gồm) của kỳ chứa <paramref name="day"/>: chính nó, Chủ nhật của tuần, hoặc ngày cuối tháng.</summary>
    public static DateOnly EndOf(DateOnly day, DashboardGranularity granularity) => granularity switch
    {
        DashboardGranularity.Day => day,
        DashboardGranularity.Week => StartOf(day, granularity).AddDays(6),
        DashboardGranularity.Month => new DateOnly(day.Year, day.Month, DateTime.DaysInMonth(day.Year, day.Month)),
        _ => throw new ArgumentOutOfRangeException(nameof(granularity)),
    };

    /// <summary>
    /// Các kỳ phủ <c>[from, to]</c> theo thứ tự thời gian, kể cả kỳ không có dữ liệu (cộng thành 0). Ngày thiếu trong
    /// <paramref name="perDay"/> tính là 0.
    /// </summary>
    public static IReadOnlyList<PeriodBucket> Bucketize(
        DateOnly from, DateOnly to, DashboardGranularity granularity, IReadOnlyDictionary<DateOnly, DayMetrics> perDay)
    {
        if (to < from)
        {
            throw new ArgumentException("Ngày kết thúc phải từ ngày bắt đầu trở đi.", nameof(to));
        }
        var buckets = new List<PeriodBucket>();
        var cursor = from;
        while (cursor <= to)
        {
            var end = EndOf(cursor, granularity);
            if (end > to)
            {
                end = to;
            }
            var sum = DayMetrics.Zero;
            for (var day = cursor; day <= end; day = day.AddDays(1))
            {
                if (perDay.TryGetValue(day, out var metrics))
                {
                    sum = sum.Plus(metrics);
                }
            }
            buckets.Add(new PeriodBucket(cursor, end, sum));
            cursor = end.AddDays(1);
        }
        return buckets;
    }

    /// <summary>
    /// Raw của <c>[start, end]</c> còn đủ để tính Unique_Visitor khi MỌI ngày trong đó chưa bị retention xóa (Req 19.9):
    /// raw được giữ cho hôm nay và <paramref name="retentionDays"/> - 1 ngày trước. Ngày cũ hơn coi là đã mất raw dù dòng nào đó
    /// có thể chưa bị xóa (kết quả bảo thủ, không cho số Unique thiếu).
    /// </summary>
    public static bool IsRawAvailable(DateOnly start, DateOnly today, int retentionDays) =>
        start >= today.AddDays(-(retentionDays - 1));
}
