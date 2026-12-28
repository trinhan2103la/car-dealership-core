using System.Threading.Tasks;
using CarDealership.CoreService.Controllers;
using Microsoft.AspNetCore.Mvc;

namespace CarDealership.CoreService.Analytics;

/// <summary>
/// Dashboard analytics cho Admin_Portal (chỉ BFF gọi, chỉ đọc). Quyền <c>Analytics.View</c> kiểm ở service; 400 theo trường khi
/// khoảng sai (không phải 1-366 ngày) hoặc Showroom ngoài Showroom_Scope.
/// </summary>
[Route("api/analytics/dashboard")]
public class DashboardController : CoreServiceController
{
    private readonly IAnalyticsDashboardAppService _dashboard;

    public DashboardController(IAnalyticsDashboardAppService dashboard)
    {
        _dashboard = dashboard;
    }

    [HttpGet]
    public virtual Task<DashboardDto> GetAsync([FromQuery] DashboardInput input) => _dashboard.GetAsync(input);
}
