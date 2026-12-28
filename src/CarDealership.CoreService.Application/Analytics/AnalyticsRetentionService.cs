using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Timing;
using Volo.Abp.Uow;

namespace CarDealership.CoreService.Analytics;

/// <summary>Kết quả một lần chạy retention. <see cref="Skipped"/> = khóa đang do lần chạy khác giữ.</summary>
public sealed record AnalyticsRetentionResult(bool Skipped, long DeletedRows, int Batches)
{
    public static AnalyticsRetentionResult SkippedRun { get; } = new(true, 0, 0);
}

/// <summary>
/// Retention_Job (Req 19.10): xóa <c>ana_events</c> cũ hơn <see cref="RetentionDays"/> ngày lịch (giờ VN) theo lô
/// <see cref="BatchSize"/> dòng. Giữ hôm nay và <c>RetentionDays - 1</c> ngày trước; <c>received_at</c> sớm hơn 00:00 của ngày
/// <c>hôm nay - (RetentionDays - 1)</c> mới bị xóa. Chỉ xóa dòng mà ngày nhận và ngày <c>client_at</c> đã có run Succeeded, nên
/// event chưa được tổng hợp không bao giờ mất. Aggregate <c>ana_daily_*</c> giữ vô hạn. Dùng khóa advisory riêng
/// (<see cref="AnalyticsJobLocks.Retention"/>); lần chạy chồng lấn ghi log "skipped".
/// </summary>
public class AnalyticsRetentionService : ITransientDependency
{
    public const int RetentionDays = 90;
    public const int BatchSize = 5000;

    private readonly IAnalyticsJobStore _store;
    private readonly IUnitOfWorkManager _unitOfWorkManager;
    private readonly IClock _clock;
    private readonly ILogger<AnalyticsRetentionService> _logger;

    public AnalyticsRetentionService(
        IAnalyticsJobStore store,
        IUnitOfWorkManager unitOfWorkManager,
        IClock clock,
        ILogger<AnalyticsRetentionService> logger)
    {
        _store = store;
        _unitOfWorkManager = unitOfWorkManager;
        _clock = clock;
        _logger = logger;
    }

    /// <summary>Mốc cắt: event có <c>received_at</c> sớm hơn mốc này (UTC) đã hết hạn.</summary>
    public static DateTime CutoffUtc(DateOnly today) => AnalyticsTime.StartOfDayUtc(today.AddDays(-(RetentionDays - 1)));

    public virtual async Task<AnalyticsRetentionResult> RunAsync(CancellationToken cancellationToken = default)
    {
        using var uow = _unitOfWorkManager.Begin(requiresNew: true, isTransactional: false);
        await using var session = await _store.TryBeginAsync(AnalyticsJobLocks.Retention);
        if (session is null)
        {
            _logger.LogInformation("Analytics retention skipped: another run holds the advisory lock.");
            return AnalyticsRetentionResult.SkippedRun;
        }

        var cutoff = CutoffUtc(AnalyticsTime.DayOf(_clock.Now));
        long total = 0;
        var batches = 0;
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var deleted = await session.DeleteExpiredEventsAsync(cutoff, BatchSize);
            if (deleted > 0)
            {
                batches++;
                total += deleted;
            }

            if (deleted < BatchSize)
            {
                break;
            }
        }

        _logger.LogInformation("Analytics retention deleted {Rows} raw event row(s) in {Batches} batch(es).", total, batches);
        await uow.CompleteAsync(cancellationToken);
        return new AnalyticsRetentionResult(false, total, batches);
    }
}
