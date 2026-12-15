using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace CarDealership.CoreService.Settings;

/// <summary>Một banner trang chủ: ảnh (https), tiêu đề tùy chọn, liên kết (https) tùy chọn.</summary>
public sealed record SiteBanner(
    [property: JsonPropertyName("imageUrl")] string ImageUrl,
    [property: JsonPropertyName("title"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Title,
    [property: JsonPropertyName("linkUrl"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? LinkUrl);

/// <summary>Một liên kết mạng xã hội: tên mạng (facebook, zalo, youtube...) và URL https.</summary>
public sealed record SiteSocialLink(
    [property: JsonPropertyName("network")] string Network,
    [property: JsonPropertyName("url")] string Url);

/// <summary>
/// Website_Setting theo schema CỐ ĐỊNH (Req 16.1): đúng 11 khóa, không hơn. Tên khóa JSON ở <see cref="SiteSettingsSchema"/>.
/// Bất biến; luôn là giá trị ĐÃ qua <see cref="SiteSettingsValidator"/> (chuỗi đã trim, hotline đã chuẩn hóa).
/// Khóa vắng mặt hoặc null nghĩa là chưa đặt.
/// </summary>
public sealed record SiteSettings
{
    public static readonly SiteSettings Empty = new();

    [JsonPropertyName("logo")] public string? Logo { get; init; }

    [JsonPropertyName("favicon")] public string? Favicon { get; init; }

    [JsonPropertyName("banners")] public IReadOnlyList<SiteBanner> Banners { get; init; } = Array.Empty<SiteBanner>();

    [JsonPropertyName("homeTitle")] public string? HomeTitle { get; init; }

    [JsonPropertyName("homeDescription")] public string? HomeDescription { get; init; }

    /// <summary>Normalized_Phone <c>+84</c> + 9 chữ số.</summary>
    [JsonPropertyName("hotline")] public string? Hotline { get; init; }

    /// <summary>Khóa KHÔNG công khai: dùng nội bộ, không bao giờ ra Public_Website (Req 16.9).</summary>
    [JsonPropertyName("contactEmail")] public string? ContactEmail { get; init; }

    [JsonPropertyName("companyAddress")] public string? CompanyAddress { get; init; }

    [JsonPropertyName("socialLinks")] public IReadOnlyList<SiteSocialLink> SocialLinks { get; init; } = Array.Empty<SiteSocialLink>();

    [JsonPropertyName("seoTitle")] public string? SeoTitle { get; init; }

    [JsonPropertyName("seoDescription")] public string? SeoDescription { get; init; }

    /// <summary>
    /// Phép chiếu công khai (Req 16.9): CHỈ các khóa có cờ công khai trong <see cref="SiteSettingsSchema"/>.
    /// Khóa không công khai không tồn tại trong kiểu trả về nên không thể lọt ra, kể cả khi giá trị là null.
    /// </summary>
    public PublicSiteSettings PublicProjection() => new()
    {
        Logo = Logo,
        Favicon = Favicon,
        Banners = Banners,
        HomeTitle = HomeTitle,
        HomeDescription = HomeDescription,
        Hotline = Hotline,
        CompanyAddress = CompanyAddress,
        SocialLinks = SocialLinks,
        SeoTitle = SeoTitle,
        SeoDescription = SeoDescription,
    };
}

/// <summary>
/// Phần công khai của <see cref="SiteSettings"/>. Khóa null KHÔNG được ghi ra JSON. Tập thuộc tính phải đúng bằng tập khóa có
/// cờ công khai của <see cref="SiteSettingsSchema"/> (có test khóa chặt).
/// </summary>
public sealed record PublicSiteSettings
{
    [JsonPropertyName("logo"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Logo { get; init; }

    [JsonPropertyName("favicon"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Favicon { get; init; }

    [JsonPropertyName("banners")] public IReadOnlyList<SiteBanner> Banners { get; init; } = Array.Empty<SiteBanner>();

    [JsonPropertyName("homeTitle"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? HomeTitle { get; init; }

    [JsonPropertyName("homeDescription"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? HomeDescription { get; init; }

    [JsonPropertyName("hotline"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Hotline { get; init; }

    [JsonPropertyName("companyAddress"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? CompanyAddress { get; init; }

    [JsonPropertyName("socialLinks")] public IReadOnlyList<SiteSocialLink> SocialLinks { get; init; } = Array.Empty<SiteSocialLink>();

    [JsonPropertyName("seoTitle"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? SeoTitle { get; init; }

    [JsonPropertyName("seoDescription"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? SeoDescription { get; init; }
}