using System;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Volo.Abp.BackgroundWorkers;
using Volo.Abp.Threading;
using Volo.Abp.Timing;

namespace CarDealership.CoreService.Analytics;

/// <summary>
/// Chạy CÙNG <see cref="AnalyticsAggregationService"/> mỗi 30 phút khi Core_API đang thức (ADR-009); cron GitHub Actions lo lúc service ngủ.
/// Chạy trùng không sao (khóa advisory, tính lại một ngày là idempotent); retention chạy ở tick trong giờ <see cref="RetentionHourVn"/>. Không ném lỗi ra ngoài.
/// </summary>
public class AnalyticsAggregationWorker : AsyncPeriodicBackgroundWorkerBase
{
    public const int PeriodMilliseconds = 30 * 60 * 1000;

    /// <summary>Giờ VN (0-23) mà lần tick của worker kèm chạy retention.</summary>
    public const int RetentionHourVn = 3;

    public AnalyticsAggregationWorker(AbpAsyncTimer timer, IServiceScopeFactory serviceScopeFactory)
        : base(timer, serviceScopeFactory)
    {
        Timer.Period = PeriodMilliseconds;
    }

    protected override async Task DoWorkAsync(PeriodicBackgroundWorkerContext workerContext)
    {
        var logger = workerContext.ServiceProvider.GetRequiredService<ILogger<AnalyticsAggregationWorker>>();
        try
        {
            var result = await workerContext.ServiceProvider.GetRequiredService<AnalyticsAggregationService>().RunAsync();
            logger.LogInformation(
                "Analytics worker tick: skipped={Skipped}, succeeded={Succeeded}, failed={Failed}.",
                result.Skipped, result.SucceededDays.Count, result.FailedDays.Count);

            var clock = workerContext.ServiceProvider.GetRequiredService<IClock>();
            if (AnalyticsTime.LocalHour(clock.Now) == RetentionHourVn)
            {
                await workerContext.ServiceProvider.GetRequiredService<AnalyticsRetentionService>().RunAsync();
            }
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Analytics worker tick failed.");
        }
    }
}
