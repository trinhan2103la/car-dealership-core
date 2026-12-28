using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Timing;
using Volo.Abp.Uow;

namespace CarDealership.CoreService.Analytics;

/// <summary>Kết quả một lần chạy aggregate. <see cref="Skipped"/> = khóa đang do lần chạy khác giữ (Req 19.12).</summary>
public sealed record AnalyticsAggregationResult(bool Skipped, IReadOnlyList<DateOnly> SucceededDays, IReadOnlyList<DateOnly> FailedDays)
{
    public static AnalyticsAggregationResult SkippedRun { get; } = new(true, Array.Empty<DateOnly>(), Array.Empty<DateOnly>());
}

/// <summary>
/// Aggregation_Job (Req 19.1, 19.6, 19.11, 19.12; ADR-009): gọi bởi <c>POST /api/jobs/analytics-aggregate</c> và ABP worker.
/// <list type="bullet">
/// <item><c>pg_try_advisory_lock</c> thất bại → ghi log "skipped" và trả ngay, không đụng dữ liệu.</item>
/// <item>Ngày cần tính: hôm nay và hôm qua (giờ VN), cộng ngày <c>Failed</c> hoặc chưa có run trong <see cref="WindowDays"/> ngày.</item>
/// <item>Mỗi ngày là MỘT transaction (xóa hàng của ngày + chèn + ghi run Succeeded). Lỗi ở một ngày thì ngày đó giữ dữ liệu
/// cũ, run ghi Failed kèm lỗi, và các ngày còn lại vẫn được tính; lần chạy sau tính bù (Req 19.11).</item>
/// </list>
/// Service tự mở unit of work riêng KHÔNG transaction và giữ một kết nối suốt lần chạy (khóa advisory gắn với kết nối).
/// </summary>
public class AnalyticsAggregationService : ITransientDependency
{
    /// <summary>Số ngày lịch (gồm hôm nay) mà job quét tìm ngày Failed/thiếu.</summary>
    public const int WindowDays = 90;

    private const int MaxErrorLength = 1000;

    private readonly IAnalyticsJobStore _store;
    private readonly IUnitOfWorkManager _unitOfWorkManager;
    private readonly IClock _clock;
    private readonly ILogger<AnalyticsAggregationService> _logger;

    public AnalyticsAggregationService(
        IAnalyticsJobStore store,
        IUnitOfWorkManager unitOfWorkManager,
        IClock clock,
        ILogger<AnalyticsAggregationService> logger)
    {
        _store = store;
        _unitOfWorkManager = unitOfWorkManager;
        _clock = clock;
        _logger = logger;
    }

    /// <summary>Danh sách ngày cần tính, theo thứ tự ưu tiên: hôm nay, hôm qua, rồi ngày Failed/thiếu từ mới đến cũ.</summary>
    public static IReadOnlyList<DateOnly> SelectDays(DateOnly today, IReadOnlyDictionary<DateOnly, string> runStatuses)
    {
        var days = new List<DateOnly> { today, today.AddDays(-1) };
        for (var offset = 2; offset < WindowDays; offset++)
        {
            var day = today.AddDays(-offset);
            if (!runStatuses.TryGetValue(day, out var status) || status != AggregationRun.Succeeded)
            {
                days.Add(day);
            }
        }

        return days;
    }

    public virtual async Task<AnalyticsAggregationResult> RunAsync(CancellationToken cancellationToken = default)
    {
        using var uow = _unitOfWorkManager.Begin(requiresNew: true, isTransactional: false);
        await using var session = await _store.TryBeginAsync(AnalyticsJobLocks.Aggregate);
        if (session is null)
        {
            _logger.LogInformation("Analytics aggregation skipped: another run holds the advisory lock.");
            return AnalyticsAggregationResult.SkippedRun;
        }

        var today = AnalyticsTime.DayOf(_clock.Now);
        var statuses = await session.GetRunStatusesAsync(today.AddDays(-(WindowDays - 1)), today);
        var succeeded = new List<DateOnly>();
        var failed = new List<DateOnly>();

        foreach (var day in SelectDays(today, statuses))
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                var inputs = await session.LoadDayInputsAsync(day);
                await session.ReplaceDayAsync(day, DayAggregator.Compute(inputs, day), NowUtc());
                succeeded.Add(day);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                failed.Add(day);
                _logger.LogError(ex, "Analytics aggregation failed for day {Day}; previous aggregate kept.", day);
                await TryRecordFailureAsync(session, day, ex);
            }
        }

        _logger.LogInformation(
            "Analytics aggregation finished: {Succeeded} day(s) succeeded, {Failed} day(s) failed.", succeeded.Count, failed.Count);
        await uow.CompleteAsync(cancellationToken);
        return new AnalyticsAggregationResult(false, succeeded, failed);
    }

    private DateTime NowUtc() => DateTime.SpecifyKind(_clock.Now.ToUniversalTime(), DateTimeKind.Utc);

    private async Task TryRecordFailureAsync(IAnalyticsJobSession session, DateOnly day, Exception ex)
    {
        var root = ex.GetBaseException();
        var text = $"{root.GetType().Name}: {root.Message}";
        try
        {
            await session.RecordFailureAsync(day, text.Length > MaxErrorLength ? text[..MaxErrorLength] : text, NowUtc());
        }
        catch (Exception recordEx)
        {
            _logger.LogError(recordEx, "Could not record the Failed run for day {Day}.", day);
        }
    }
}
