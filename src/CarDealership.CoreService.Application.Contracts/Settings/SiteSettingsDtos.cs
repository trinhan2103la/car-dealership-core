using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using Volo.Abp.Application.Services;

namespace CarDealership.CoreService.Settings;

public class SiteBannerDto
{
    public string ImageUrl { get; set; } = string.Empty;

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Title { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? LinkUrl { get; set; }
}

public class SiteSocialLinkDto
{
    public string Network { get; set; } = string.Empty;

    public string Url { get; set; } = string.Empty;
}

/// <summary>Toàn bộ Website_Setting (11 khóa của schema cố định, Req 16.1) cho Admin_Portal. Khóa chưa đặt là null/mảng rỗng.</summary>
public class SiteSettingsValuesDto
{
    public string? Logo { get; set; }

    public string? Favicon { get; set; }

    public List<SiteBannerDto> Banners { get; set; } = new();

    public string? HomeTitle { get; set; }

    public string? HomeDescription { get; set; }

    /// <summary>Normalized_Phone.</summary>
    public string? Hotline { get; set; }

    /// <summary>Khóa KHÔNG công khai: không có trong <see cref="PublicSiteSettingsDto"/>.</summary>
    public string? ContactEmail { get; set; }

    public string? CompanyAddress { get; set; }

    public List<SiteSocialLinkDto> SocialLinks { get; set; } = new();

    public string? SeoTitle { get; set; }

    public string? SeoDescription { get; set; }
}

public class SiteSettingsDto
{
    public SiteSettingsValuesDto Values { get; set; } = new();

    /// <summary>Null khi chưa từng lưu. Gửi lại nguyên giá trị này khi sửa để phát hiện xung đột phiên bản (409).</summary>
    public string? ConcurrencyStamp { get; set; }

    public DateTime? LastModificationTime { get; set; }
}

/// <summary>
/// Yêu cầu lưu Website_Setting. <see cref="Values"/> là JSON THÔ (không bind vào DTO có kiểu) để phát hiện khóa ngoài schema
/// (Req 16.2) và gom lỗi theo từng khóa (Req 16.4). Toàn bộ hoặc không gì: có một khóa sai thì không lưu gì.
/// </summary>
public class SaveSiteSettingsInput
{
    public JsonElement? Values { get; set; }

    /// <summary>Tùy chọn: có gửi thì lệch phiên bản trả 409.</summary>
    public string? ConcurrencyStamp { get; set; }
}

/// <summary>
/// Phần công khai của Website_Setting cho Public_Website (Req 16.9). KHÔNG có khóa không công khai; khóa null vắng mặt hoàn toàn.
/// </summary>
public class PublicSiteSettingsDto
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Logo { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Favicon { get; set; }

    public List<SiteBannerDto> Banners { get; set; } = new();

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? HomeTitle { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? HomeDescription { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Hotline { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? CompanyAddress { get; set; }

    public List<SiteSocialLinkDto> SocialLinks { get; set; } = new();

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? SeoTitle { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? SeoDescription { get; set; }
}

/// <summary>Website_Setting (Req 16). Đọc/ghi cần Permission <c>Settings.Manage</c>; bản công khai không cần phiên Admin.</summary>
public interface ISiteSettingsAppService : IApplicationService
{
    /// <summary>403 thiếu quyền. Chưa từng lưu thì trả giá trị rỗng, <c>ConcurrencyStamp</c> null.</summary>
    Task<SiteSettingsDto> GetAsync();

    /// <summary>
    /// Toàn bộ hoặc không gì: 400 liệt kê MỌI khóa lỗi (khóa ngoài schema, URL không https, vượt độ dài, quá 5 banner/10 liên kết...)
    /// và giữ nguyên giá trị cũ; 403 thiếu quyền; 409 lệch phiên bản. Lưu có thay đổi ghi đúng một Audit_Log; không đổi thì không ghi.
    /// </summary>
    Task<SiteSettingsDto> UpdateAsync(SaveSiteSettingsInput input);

    /// <summary>Chỉ khóa công khai (Req 16.9).</summary>
    Task<PublicSiteSettingsDto> GetPublicAsync();
}