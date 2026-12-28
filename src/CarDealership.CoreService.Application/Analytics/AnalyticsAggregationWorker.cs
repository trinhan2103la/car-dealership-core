using System;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Volo.Abp.BackgroundWorkers;
using Volo.Abp.Threading;
using Volo.Abp.Timing;

namespace CarDealership.CoreService.Analytics;

/// <summary>
/// ABP background worker chạy CÙNG <see cref="AnalyticsAggregationService"/> mỗi 30 phút khi Core_API đang thức (ADR-009);
/// cron của GitHub Actions lo phần khi service ngủ. Hai nơi cùng chạy không sao vì khóa advisory (lần sau trả "skipped") và
/// vì tính lại một ngày là idempotent. Retention chạy ở các lần tick trong giờ <see cref="RetentionHourVn"/> (giờ VN),
/// mỗi ngày tối đa vài lần (retention rẻ và idempotent). Worker không bao giờ ném lỗi ra ngoài (lỗi chỉ ghi log).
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
