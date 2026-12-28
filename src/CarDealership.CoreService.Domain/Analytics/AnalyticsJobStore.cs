using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace CarDealership.CoreService.Analytics;

/// <summary>Tên khóa advisory của các job analytics. Khóa thật là <c>hashtextextended(name, 0)</c> (bigint) trong PostgreSQL.</summary>
public static class AnalyticsJobLocks
{
    public const string Aggregate = "ana-aggregate";
    public const string Retention = "ana-retention";
}

/// <summary>Dữ liệu thô một ngày cần để tính aggregate (Req 19.2-19.5).</summary>
/// <param name="Events">
/// <c>ana_events</c> có <c>client_at</c> trong <c>[00:00 của ngày trước, 00:00 của ngày sau)</c> giờ VN: ngày D cùng
/// <see cref="CarViewAggregator.LookbackDays"/> ngày lùi (mốc khử trùng lặp) và 30 phút lùi của traffic nằm trọn trong đó.
/// </param>
/// <param name="Leads">Lead tạo trong ngày D (giờ VN).</param>
public sealed record AggregationDayInputs(IReadOnlyList<AnalyticsEvent> Events, IReadOnlyList<LeadFact> Leads);

/// <summary>Kết quả tính của một ngày, ghi nguyên vẹn bằng một transaction (xóa hàng của ngày rồi chèn).</summary>
public sealed record AggregationDayResult(
    IReadOnlyList<DailyTraffic> Traffic,
    IReadOnlyList<DailyCarViews> CarViews,
    IReadOnlyList<DailyLeads> Leads,
    IReadOnlyList<DailyTestDrives> TestDrives);

/// <summary>
/// Mở một phiên job giữ <c>pg_try_advisory_lock</c> (khóa gắn với kết nối nên phiên giữ MỘT kết nối suốt lần chạy).
/// Cài đặt ở lớp EF. Chủ phiên phải <c>Dispose</c> để nhả khóa.
/// </summary>
public interface IAnalyticsJobStore
{
    /// <summary>Phiên đã giữ khóa <paramref name="lockName"/>; <c>null</c> nếu khóa đang do lần chạy khác giữ.</summary>
    Task<IAnalyticsJobSession?> TryBeginAsync(string lockName);
}

/// <summary>Các thao tác DB của một lần chạy job, trên cùng một kết nối đang giữ khóa.</summary>
public interface IAnalyticsJobSession : IAsyncDisposable
{
    /// <summary>Trạng thái run theo ngày trong <c>[from, to]</c>; ngày chưa có run không có trong kết quả.</summary>
    Task<IReadOnlyDictionary<DateOnly, string>> GetRunStatusesAsync(DateOnly from, DateOnly to);

    Task<AggregationDayInputs> LoadDayInputsAsync(DateOnly day);

    /// <summary>
    /// Trong MỘT transaction: <c>DELETE … WHERE day = D</c> ở bốn bảng <c>ana_daily_*</c>, <c>INSERT</c> kết quả, rồi ghi
    /// run <c>Succeeded</c>. Lỗi ở bất kỳ bước nào thì transaction hủy, dữ liệu cũ của ngày giữ nguyên (Req 19.6).
    /// </summary>
    Task ReplaceDayAsync(DateOnly day, AggregationDayResult result, DateTime computedAtUtc);

    /// <summary>Ghi run <c>Failed</c> kèm lỗi (ngoài transaction đã hủy của ngày đó).</summary>
    Task RecordFailureAsync(DateOnly day, string error, DateTime computedAtUtc);

    /// <summary>
    /// Xóa tối đa <paramref name="batchSize"/> dòng <c>ana_events</c> có <c>received_at &lt; cutoffUtc</c> mà ngày nhận VÀ ngày
    /// <c>client_at</c> (giờ VN) đều đã có run Succeeded. Trả số dòng đã xóa.
    /// </summary>
    Task<int> DeleteExpiredEventsAsync(DateTime cutoffUtc, int batchSize);
}
