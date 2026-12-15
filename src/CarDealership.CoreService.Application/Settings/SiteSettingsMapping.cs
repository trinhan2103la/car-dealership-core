using System.Collections.Generic;
using System.Linq;

namespace CarDealership.CoreService.Settings;

/// <summary>Ánh xạ SiteSettings ↔ DTO và ảnh chụp cho Audit_Log.</summary>
internal static class SiteSettingsMapping
{
    public static SiteSettingsValuesDto ToDto(SiteSettings s) => new()
    {
        Logo = s.Logo,
        Favicon = s.Favicon,
        Banners = s.Banners.Select(b => new SiteBannerDto { ImageUrl = b.ImageUrl, Title = b.Title, LinkUrl = b.LinkUrl }).ToList(),
        HomeTitle = s.HomeTitle,
        HomeDescription = s.HomeDescription,
        Hotline = s.Hotline,
        ContactEmail = s.ContactEmail,
        CompanyAddress = s.CompanyAddress,
        SocialLinks = s.SocialLinks.Select(l => new SiteSocialLinkDto { Network = l.Network, Url = l.Url }).ToList(),
        SeoTitle = s.SeoTitle,
        SeoDescription = s.SeoDescription,
    };

    public static PublicSiteSettingsDto ToPublicDto(SiteSettings settings)
    {
        var p = settings.PublicProjection();
        return new PublicSiteSettingsDto
        {
            Logo = p.Logo,
            Favicon = p.Favicon,
            Banners = p.Banners.Select(b => new SiteBannerDto { ImageUrl = b.ImageUrl, Title = b.Title, LinkUrl = b.LinkUrl }).ToList(),
            HomeTitle = p.HomeTitle,
            HomeDescription = p.HomeDescription,
            Hotline = p.Hotline,
            CompanyAddress = p.CompanyAddress,
            SocialLinks = p.SocialLinks.Select(l => new SiteSocialLinkDto { Network = l.Network, Url = l.Url }).ToList(),
            SeoTitle = p.SeoTitle,
            SeoDescription = p.SeoDescription,
        };
    }

    /// <summary>Mỗi khóa của schema một mục (null khi chưa đặt) để Audit_Log liệt kê đúng các khóa đổi với giá trị trước/sau.</summary>
    public static IReadOnlyDictionary<string, object?> Snapshot(SiteSettings s) => new Dictionary<string, object?>
    {
        [SiteSettingsSchema.Logo] = s.Logo,
        [SiteSettingsSchema.Favicon] = s.Favicon,
        [SiteSettingsSchema.Banners] = s.Banners.Select(b => new Dictionary<string, object?> { ["imageUrl"] = b.ImageUrl, ["title"] = b.Title, ["linkUrl"] = b.LinkUrl }).ToList(),
        [SiteSettingsSchema.HomeTitle] = s.HomeTitle,
        [SiteSettingsSchema.HomeDescription] = s.HomeDescription,
        [SiteSettingsSchema.Hotline] = s.Hotline,
        [SiteSettingsSchema.ContactEmail] = s.ContactEmail,
        [SiteSettingsSchema.CompanyAddress] = s.CompanyAddress,
        [SiteSettingsSchema.SocialLinks] = s.SocialLinks.Select(l => new Dictionary<string, object?> { ["network"] = l.Network, ["url"] = l.Url }).ToList(),
        [SiteSettingsSchema.SeoTitle] = s.SeoTitle,
        [SiteSettingsSchema.SeoDescription] = s.SeoDescription,
    };
}