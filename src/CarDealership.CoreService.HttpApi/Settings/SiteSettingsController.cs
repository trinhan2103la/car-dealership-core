using System.Threading.Tasks;
using CarDealership.CoreService.Controllers;
using Microsoft.AspNetCore.Mvc;

namespace CarDealership.CoreService.Settings;

/// <summary>
/// Website_Setting (chỉ BFF gọi, Service_Credential scope=bff). Quyền <c>Settings.Manage</c> kiểm ở
/// <see cref="SiteSettingsAppService"/>: 400 liệt kê từng khóa lỗi (toàn bộ hoặc không gì), 403 thiếu quyền, 409 lệch phiên bản.
/// <c>GET public</c> chỉ trả khóa công khai, không cần phiên Admin.
/// </summary>
[Route("api/settings/site")]
public class SiteSettingsController : CoreServiceController
{
    private readonly ISiteSettingsAppService _settings;

    public SiteSettingsController(ISiteSettingsAppService settings)
    {
        _settings = settings;
    }

    [HttpGet]
    public virtual Task<SiteSettingsDto> GetAsync() => _settings.GetAsync();

    [HttpPut]
    public virtual Task<SiteSettingsDto> UpdateAsync([FromBody] SaveSiteSettingsInput input) => _settings.UpdateAsync(input);

    [HttpGet("public")]
    public virtual Task<PublicSiteSettingsDto> GetPublicAsync() => _settings.GetPublicAsync();
}