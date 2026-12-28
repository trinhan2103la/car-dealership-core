using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace CarDealership.CoreService.Analytics;

/// <summary>Lý do một Analytics_Event bị loại (<c>ana_drop_counters.reason</c>, Req 18.7).</summary>
public static class AnalyticsDropReasons
{
    // Do BFF đếm và gửi kèm trong batch kế tiếp (trường dropped).
    public const string InvalidSchema = "invalid_schema";
    public const string UnsupportedType = "unsupported_type";
    public const string Bot = "bot";
    public const string AdminSession = "admin_session";
    public const string RateLimited = "rate_limited";

    // Do chính Core_API đếm khi nhận event.
    public const string UnknownCarModel = "unknown_car_model";
    public const string ClockSkew = "clock_skew";

    /// <summary>Chỉ các lý do BFF được phép gửi; lý do khác (kể cả lý do của Core) trong <c>dropped</c> bị bỏ qua.</summary>
    public static readonly IReadOnlySet<string> FromBff = new HashSet<string>(StringComparer.Ordinal)
    {
        InvalidSchema, UnsupportedType, Bot, AdminSession, RateLimited,
    };
}

/// <summary>
/// Ngày lịch Asia/Ho_Chi_Minh. Múi giờ này là UTC+7 cố định, không có giờ mùa hè, nên dùng offset hằng thay cho
/// <c>TimeZoneInfo</c> (cùng quy ước với <c>TestDriveWindow</c>; không phụ thuộc dữ liệu múi giờ của hệ điều hành).
/// </summary>
public static class AnalyticsTime
{
    public static readonly TimeSpan LocalOffset = TimeSpan.FromHours(7);

    /// <summary>Ngày lịch giờ VN của một thời điểm UTC.</summary>
    public static DateOnly DayOf(DateTime utc) => DateOnly.FromDateTime(utc.ToUniversalTime() + LocalOffset);

    /// <summary>Giờ (0-23) theo giờ VN của một thời điểm UTC.</summary>
    public static int LocalHour(DateTime utc) => (utc.ToUniversalTime() + LocalOffset).Hour;

    /// <summary>00:00 giờ VN của <paramref name="day"/>, quy ra UTC.</summary>
    public static DateTime StartOfDayUtc(DateOnly day) =>
        DateTime.SpecifyKind(day.ToDateTime(TimeOnly.MinValue) - LocalOffset, DateTimeKind.Utc);
}

/// <summary>Cấu hình Analytics. <see cref="EventsAreDemo"/>: event nhận ở Environment dev/demo được gắn <c>is_demo</c> (Req 25).</summary>
public class AnalyticsOptions
{
    public bool EventsAreDemo { get; set; }
}

/// <summary>Một event đã qua kiểm của Core_API, sẵn sàng ghi.</summary>
public sealed record AnalyticsEventRow(
    string Type, Guid VisitorId, string Path, Guid? CarModelId, string ReferrerDomain, string Device, DateTime ClientAtUtc);

/// <summary>
/// Kho ghi cho ingest (cài đặt ở lớp EF). <see cref="SaveAsync"/> chạy trong unit of work hiện tại: insert event và
/// upsert drop counter cùng một transaction (Req 18.7).
/// </summary>
public interface IAnalyticsIngestStore
{
    /// <summary>Trong <paramref name="ids"/>, những CarModel có tồn tại (mọi trạng thái).</summary>
    Task<IReadOnlySet<Guid>> FindExistingCarModelsAsync(IReadOnlyCollection<Guid> ids);

    /// <summary>
    /// Ghi event (<c>received_at = receivedAtUtc</c>, <c>is_demo = isDemo</c>) và cộng dồn <paramref name="drops"/> vào
    /// <c>ana_drop_counters</c> của <paramref name="day"/> bằng <c>INSERT … ON CONFLICT (day, reason) DO UPDATE</c>.
    /// </summary>
    Task SaveAsync(
        IReadOnlyList<AnalyticsEventRow> events,
        IReadOnlyDictionary<string, long> drops,
        DateOnly day,
        DateTime receivedAtUtc,
        bool isDemo);
}
