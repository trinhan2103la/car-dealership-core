using System;

namespace CarDealership.CoreService.Settings;

/// <summary>Giới hạn của Website_Setting (Req 16.3). Một nguồn duy nhất cho validation, mapping và test.</summary>
public static class SiteSettingsConsts
{
    public const int HomeTitleMaxLength = 120;
    public const int HomeDescriptionMaxLength = 500;
    public const int CompanyAddressMaxLength = 300;
    public const int SeoTitleMaxLength = 70;
    public const int SeoDescriptionMaxLength = 160;

    public const int BannersMaxCount = 5;
    public const int SocialLinksMaxCount = 10;

    public const int BannerTitleMaxLength = 120;
    public const int SocialNetworkMaxLength = 50;

    /// <summary>Loại thực thể ghi trong <c>aud_entries.entity_type</c> (Req 17.1).</summary>
    public const string EntityType = "SiteSettings";

    /// <summary>Id cố định của dòng duy nhất trong <c>set_site_settings</c> (CHECK trong DB chặn dòng thứ hai).</summary>
    public static readonly Guid SingletonId = new("00000000-0000-0000-0000-0000000000a1");
}