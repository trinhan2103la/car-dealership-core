using System.Threading.Tasks;
using CarDealership.CoreService.Controllers;
using Microsoft.AspNetCore.Mvc;

namespace CarDealership.CoreService.Analytics;

/// <summary>
/// Nhận batch Analytics_Event đã lọc từ BFF (chỉ BFF gọi; Edge key + Service_Credential scope=bff qua fallback policy ServiceBff).
/// Không có đường đọc event thô.
/// </summary>
[Route("api/analytics/events")]
public class AnalyticsEventsController : CoreServiceController
{
    private readonly IAnalyticsIngestAppService _ingest;

    public AnalyticsEventsController(IAnalyticsIngestAppService ingest)
    {
        _ingest = ingest;
    }

    [HttpPost]
    public virtual Task<IngestAnalyticsResultDto> IngestAsync([FromBody] IngestAnalyticsInput input) => _ingest.IngestAsync(input);
}
