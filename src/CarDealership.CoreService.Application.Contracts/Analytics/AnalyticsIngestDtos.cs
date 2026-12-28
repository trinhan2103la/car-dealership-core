using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Threading.Tasks;
using Volo.Abp.Application.Services;

namespace CarDealership.CoreService.Analytics;

/// <summary>
/// Một Analytics_Event đã qua bộ lọc của BFF (camelCase). Không có IP, User-Agent hay thông tin cá nhân (Req 18.6).
/// Core kiểm lại từng event; event sai định dạng không làm hỏng cả batch mà được đếm vào <c>invalid_schema</c>.
/// </summary>
public class IngestEventInput
{
    /// <summary><c>page_view</c> hoặc <c>car_detail_view</c>.</summary>
    public string? Type { get; set; }
    public Guid VisitorId { get; set; }
    /// <summary>Đường dẫn đã bỏ query, bắt đầu bằng <c>/</c>, tối đa 512 ký tự.</summary>
    public string? Path { get; set; }
    public Guid? CarModelId { get; set; }
    /// <summary>Domain nguồn (chữ thường) hoặc rỗng.</summary>
    public string? ReferrerDomain { get; set; }
    /// <summary><c>mobile</c>, <c>tablet</c> hoặc <c>desktop</c>.</summary>
    public string? Device { get; set; }
    /// <summary>Thời điểm phía client, ISO 8601 có offset.</summary>
    public DateTimeOffset ClientAt { get; set; }
}

/// <summary>Batch từ BFF: event đã lọc (tối đa 10) và bộ đếm event BFF đã loại <c>{reason: count}</c>. Batch có thể chỉ có <c>dropped</c>.</summary>
public class IngestAnalyticsInput
{
    [MaxLength(10)]
    public List<IngestEventInput> Events { get; set; } = new();

    public Dictionary<string, long> Dropped { get; set; } = new();
}

public class IngestAnalyticsResultDto
{
    public int Accepted { get; set; }
    public int Rejected { get; set; }
}

public interface IAnalyticsIngestAppService : IApplicationService
{
    Task<IngestAnalyticsResultDto> IngestAsync(IngestAnalyticsInput input);
}
