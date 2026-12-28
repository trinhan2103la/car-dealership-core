using System.Threading.Tasks;

namespace CarDealership.CoreService.Analytics;

/// <summary>
/// Cầu nối giữa <c>/api/jobs/*</c> và hai service job. Controller chỉ nhận JWT <c>scope=jobs</c> (policy ServiceJobs do convention
/// của Host gắn cho mọi route dưới <c>api/jobs</c>).
/// </summary>
public class AnalyticsJobAppService : CoreServiceAppService, IAnalyticsJobAppService
{
    private readonly AnalyticsAggregationService _aggregation;
    private readonly AnalyticsRetentionService _retention;

    public AnalyticsJobAppService(AnalyticsAggregationService aggregation, AnalyticsRetentionService retention)
    {
        _aggregation = aggregation;
        _retention = retention;
    }

    public virtual async Task<AnalyticsAggregateJobResultDto> AggregateAsync()
    {
        var result = await _aggregation.RunAsync();
        return new AnalyticsAggregateJobResultDto
        {
            Skipped = result.Skipped,
            DaysSucceeded = result.SucceededDays.Count,
            DaysFailed = result.FailedDays.Count,
        };
    }

    public virtual async Task<AnalyticsRetentionJobResultDto> RetentionAsync()
    {
        var result = await _retention.RunAsync();
        return new AnalyticsRetentionJobResultDto { Skipped = result.Skipped, DeletedRows = result.DeletedRows, Batches = result.Batches };
    }
}
