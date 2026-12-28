using System.Threading.Tasks;
using CarDealership.CoreService.Analytics;
using CarDealership.CoreService.Controllers;
using Microsoft.AspNetCore.Mvc;

namespace CarDealership.CoreService.Jobs;

/// <summary>
/// Job nền do cron gọi (GitHub Actions → BFF <c>/internal/jobs/:name</c> → đây). Route dưới <c>api/jobs</c> tự dùng policy
/// ServiceJobs (JWT <c>scope=jobs</c>); JWT <c>scope=bff</c> nhận 403 (ADR-004, ADR-009). Hai job dùng khóa advisory riêng
/// nên gọi chồng chỉ có một lần chạy thật, lần còn lại trả <c>skipped</c>.
/// </summary>
[Route("api/jobs")]
public class JobsController : CoreServiceController
{
    private readonly IAnalyticsJobAppService _jobs;

    public JobsController(IAnalyticsJobAppService jobs)
    {
        _jobs = jobs;
    }

    [HttpPost("analytics-aggregate")]
    public virtual Task<AnalyticsAggregateJobResultDto> AggregateAsync() => _jobs.AggregateAsync();

    [HttpPost("analytics-retention")]
    public virtual Task<AnalyticsRetentionJobResultDto> RetentionAsync() => _jobs.RetentionAsync();
}
