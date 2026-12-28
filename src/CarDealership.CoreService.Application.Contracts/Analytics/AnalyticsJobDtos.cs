using System.Threading.Tasks;
using Volo.Abp.Application.Services;

namespace CarDealership.CoreService.Analytics;

/// <summary>Kết quả <c>POST /api/jobs/analytics-aggregate</c>. <c>Skipped</c> = lần chạy khác đang giữ khóa advisory.</summary>
public class AnalyticsAggregateJobResultDto
{
    public bool Skipped { get; set; }

    /// <summary>Số ngày đã tính xong (run Succeeded).</summary>
    public int DaysSucceeded { get; set; }

    /// <summary>Số ngày bị lỗi (run Failed, dữ liệu cũ của ngày đó giữ nguyên, lần sau tính bù).</summary>
    public int DaysFailed { get; set; }
}

/// <summary>Kết quả <c>POST /api/jobs/analytics-retention</c>.</summary>
public class AnalyticsRetentionJobResultDto
{
    public bool Skipped { get; set; }

    /// <summary>Số dòng <c>ana_events</c> đã xóa.</summary>
    public long DeletedRows { get; set; }

    /// <summary>Số lô (tối đa 5.000 dòng mỗi lô) đã xóa.</summary>
    public int Batches { get; set; }
}

/// <summary>Job analytics do cron (qua BFF, JWT <c>scope=jobs</c>) gọi.</summary>
public interface IAnalyticsJobAppService : IApplicationService
{
    Task<AnalyticsAggregateJobResultDto> AggregateAsync();

    Task<AnalyticsRetentionJobResultDto> RetentionAsync();
}
