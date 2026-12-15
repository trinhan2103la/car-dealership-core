using System.Collections.Generic;
using System.Linq;

namespace CarDealership.CoreService.Settings;

/// <summary>Kiểu giá trị của một khóa Website_Setting; quyết định cách validate.</summary>
public enum SiteSettingKind
{
    HttpsUrl,
    Text,
    Hotline,
    Email,
    BannerList,
    SocialLinkList,
}

/// <summary>Một khóa trong schema: tên JSON, kiểu, độ dài tối đa (với kiểu Text), cờ công khai.</summary>
public sealed record SiteSettingKey(string Name, SiteSettingKind Kind, bool IsPublic, int MaxLength = 0);

/// <summary>
/// Schema CỐ ĐỊNH của Website_Setting (Req 16.1, design: <c>Domain/Settings/SiteSettingsSchema</c>): 11 khóa, mỗi khóa có cờ
/// công khai định nghĩa trước. Khóa ngoài danh sách này bị từ chối (Req 16.2). Là nguồn duy nhất cho validator, phép chiếu công
/// khai và audit.
/// </summary>
public static class SiteSettingsSchema
{
    public const string Logo = "logo";
    public const string Favicon = "favicon";
    public const string Banners = "banners";
    public const string HomeTitle = "homeTitle";
    public const string HomeDescription = "homeDescription";
    public const string Hotline = "hotline";
    public const string ContactEmail = "contactEmail";
    public const string CompanyAddress = "companyAddress";
    public const string SocialLinks = "socialLinks";
    public const string SeoTitle = "seoTitle";
    public const string SeoDescription = "seoDescription";

    public static readonly IReadOnlyList<SiteSettingKey> Keys = new[]
    {
        new SiteSettingKey(Logo, SiteSettingKind.HttpsUrl, IsPublic: true),
        new SiteSettingKey(Favicon, SiteSettingKind.HttpsUrl, IsPublic: true),
        new SiteSettingKey(Banners, SiteSettingKind.BannerList, IsPublic: true),
        new SiteSettingKey(HomeTitle, SiteSettingKind.Text, IsPublic: true, SiteSettingsConsts.HomeTitleMaxLength),
        new SiteSettingKey(HomeDescription, SiteSettingKind.Text, IsPublic: true, SiteSettingsConsts.HomeDescriptionMaxLength),
        new SiteSettingKey(Hotline, SiteSettingKind.Hotline, IsPublic: true),
        // Không công khai: email nội bộ (nhận thông báo Lead), không hiển thị trên Public_Website.
        new SiteSettingKey(ContactEmail, SiteSettingKind.Email, IsPublic: false),
        new SiteSettingKey(CompanyAddress, SiteSettingKind.Text, IsPublic: true, SiteSettingsConsts.CompanyAddressMaxLength),
        new SiteSettingKey(SocialLinks, SiteSettingKind.SocialLinkList, IsPublic: true),
        new SiteSettingKey(SeoTitle, SiteSettingKind.Text, IsPublic: true, SiteSettingsConsts.SeoTitleMaxLength),
        new SiteSettingKey(SeoDescription, SiteSettingKind.Text, IsPublic: true, SiteSettingsConsts.SeoDescriptionMaxLength),
    };

    public static readonly IReadOnlySet<string> Names = Keys.Select(k => k.Name).ToHashSet(System.StringComparer.Ordinal);

    public static readonly IReadOnlySet<string> PublicNames =
        Keys.Where(k => k.IsPublic).Select(k => k.Name).ToHashSet(System.StringComparer.Ordinal);

    public static readonly IReadOnlySet<string> NonPublicNames =
        Keys.Where(k => !k.IsPublic).Select(k => k.Name).ToHashSet(System.StringComparer.Ordinal);

    public static SiteSettingKey? Find(string name) => Keys.FirstOrDefault(k => string.Equals(k.Name, name, System.StringComparison.Ordinal));
}