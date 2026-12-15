using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using CarDealership.CoreService.Phones;
using CarDealership.CoreService.Text;

namespace CarDealership.CoreService.Settings;

/// <summary>
/// Kết quả validate: <see cref="Value"/> có khi và chỉ khi <see cref="Errors"/> rỗng. Lỗi gom THEO TỪNG KHÓA (Req 16.4):
/// khóa cấp cao <c>homeTitle</c>, phần tử lồng <c>banners[2].imageUrl</c>.
/// </summary>
public sealed record SiteSettingsValidationResult(SiteSettings? Value, FieldErrors Errors)
{
    public bool IsValid => Value is not null;
}

/// <summary>
/// Validator có kiểu cho Website_Setting (Req 16.1–16.4): nhận JSON thô của request, từ chối TOÀN BỘ nếu có bất kỳ khóa lạ
/// hoặc giá trị sai (không có chấp nhận một phần), và gom MỌI lỗi trong một lần chạy.
/// Quy tắc: URL https ≤ 2048, email ≤ 254, hotline chuẩn hóa được, các độ dài ở <see cref="SiteSettingsConsts"/>,
/// 0–5 banner, 0–10 liên kết mạng xã hội. Chuỗi được trim; chuỗi rỗng sau trim coi như chưa đặt (null).
/// </summary>
public static class SiteSettingsValidator
{
    private static readonly HashSet<string> BannerKeys = new(StringComparer.Ordinal) { "imageUrl", "title", "linkUrl" };
    private static readonly HashSet<string> SocialKeys = new(StringComparer.Ordinal) { "network", "url" };

    public static SiteSettingsValidationResult Validate(JsonElement? values)
    {
        var errors = new FieldErrors();
        if (values is not { ValueKind: JsonValueKind.Object } root)
        {
            errors.Add("values", "Giá trị cần là một đối tượng JSON chứa các khóa cấu hình.");
            return new SiteSettingsValidationResult(null, errors);
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        string? logo = null, favicon = null, homeTitle = null, homeDescription = null, hotline = null, contactEmail = null,
            companyAddress = null, seoTitle = null, seoDescription = null;
        IReadOnlyList<SiteBanner> banners = Array.Empty<SiteBanner>();
        IReadOnlyList<SiteSocialLink> socialLinks = Array.Empty<SiteSocialLink>();

        foreach (var property in root.EnumerateObject())
        {
            var name = property.Name;
            var key = SiteSettingsSchema.Find(name);
            if (key is null)
            {
                errors.Add(name, "Khóa không thuộc schema Website_Setting.");
                continue;
            }

            if (!seen.Add(name))
            {
                errors.Add(name, "Khóa bị khai báo nhiều lần.");
                continue;
            }

            switch (name)
            {
                case SiteSettingsSchema.Logo: logo = ReadUrl(property.Value, name, errors); break;
                case SiteSettingsSchema.Favicon: favicon = ReadUrl(property.Value, name, errors); break;
                case SiteSettingsSchema.HomeTitle: homeTitle = ReadText(property.Value, key, errors); break;
                case SiteSettingsSchema.HomeDescription: homeDescription = ReadText(property.Value, key, errors); break;
                case SiteSettingsSchema.CompanyAddress: companyAddress = ReadText(property.Value, key, errors); break;
                case SiteSettingsSchema.SeoTitle: seoTitle = ReadText(property.Value, key, errors); break;
                case SiteSettingsSchema.SeoDescription: seoDescription = ReadText(property.Value, key, errors); break;
                case SiteSettingsSchema.Hotline: hotline = ReadHotline(property.Value, name, errors); break;
                case SiteSettingsSchema.ContactEmail: contactEmail = ReadEmail(property.Value, name, errors); break;
                case SiteSettingsSchema.Banners: banners = ReadBanners(property.Value, name, errors); break;
                case SiteSettingsSchema.SocialLinks: socialLinks = ReadSocialLinks(property.Value, name, errors); break;
            }
        }

        if (errors.Any)
        {
            return new SiteSettingsValidationResult(null, errors);
        }

        return new SiteSettingsValidationResult(
            new SiteSettings
            {
                Logo = logo,
                Favicon = favicon,
                Banners = banners,
                HomeTitle = homeTitle,
                HomeDescription = homeDescription,
                Hotline = hotline,
                ContactEmail = contactEmail,
                CompanyAddress = companyAddress,
                SocialLinks = socialLinks,
                SeoTitle = seoTitle,
                SeoDescription = seoDescription,
            },
            errors);
    }

    /// <summary>Ném <c>AbpValidationException</c> (400) liệt kê mọi khóa lỗi; trả giá trị đã chuẩn hóa khi hợp lệ.</summary>
    public static SiteSettings ValidateOrThrow(JsonElement? values)
    {
        var result = Validate(values);
        result.Errors.ThrowIfAny();
        return result.Value!;
    }

    // ---------------------------------------------------------------- đọc từng kiểu giá trị

    /// <summary>Chuỗi hoặc null (chưa đặt). Kiểu JSON khác → lỗi. Trim; rỗng sau trim → null.</summary>
    private static bool TryReadString(JsonElement element, string member, FieldErrors errors, out string? value)
    {
        value = null;
        switch (element.ValueKind)
        {
            case JsonValueKind.Null:
                return true;
            case JsonValueKind.String:
                var trimmed = element.GetString()?.Trim();
                value = string.IsNullOrEmpty(trimmed) ? null : trimmed;
                return true;
            default:
                errors.Add(member, "Giá trị phải là chuỗi.");
                return false;
        }
    }

    private static string? ReadText(JsonElement element, SiteSettingKey key, FieldErrors errors)
    {
        if (!TryReadString(element, key.Name, errors, out var value) || value is null)
        {
            return null;
        }

        if (value.Length > key.MaxLength)
        {
            errors.Add(key.Name, $"Dài tối đa {key.MaxLength} ký tự.");
            return null;
        }

        return value;
    }

    private static string? ReadUrl(JsonElement element, string member, FieldErrors errors)
    {
        if (!TryReadString(element, member, errors, out var value) || value is null)
        {
            return null;
        }

        if (!HttpsUrl.IsValid(value))
        {
            errors.Add(member, $"Phải là URL hợp lệ có scheme https, dài tối đa {HttpsUrl.MaxLength} ký tự.");
            return null;
        }

        return value;
    }

    private static string? ReadEmail(JsonElement element, string member, FieldErrors errors)
    {
        if (!TryReadString(element, member, errors, out var value) || value is null)
        {
            return null;
        }

        if (!EmailAddressRule.IsValid(value))
        {
            errors.Add(member, $"Email không đúng định dạng hoặc dài hơn {EmailAddressRule.MaxLength} ký tự.");
            return null;
        }

        return value;
    }

    private static string? ReadHotline(JsonElement element, string member, FieldErrors errors)
    {
        if (!TryReadString(element, member, errors, out var value) || value is null)
        {
            return null;
        }

        if (!PhoneNumber.TryNormalize(value, out var normalized))
        {
            errors.Add(member, "Hotline không hợp lệ (0/84/+84 và 9 chữ số).");
            return null;
        }

        return normalized;
    }

    private static IReadOnlyList<SiteBanner> ReadBanners(JsonElement element, string member, FieldErrors errors)
    {
        var items = ReadArray(element, member, SiteSettingsConsts.BannersMaxCount, "banner", errors);
        var result = new List<SiteBanner>();
        for (var i = 0; i < items.Count; i++)
        {
            var path = $"{member}[{i}]";
            var item = items[i];
            if (item.ValueKind != JsonValueKind.Object)
            {
                errors.Add(path, "Mỗi banner phải là một đối tượng.");
                continue;
            }

            string? image = null, title = null, link = null;
            var ok = RejectUnknownKeys(item, BannerKeys, path, errors);
            foreach (var p in item.EnumerateObject())
            {
                switch (p.Name)
                {
                    case "imageUrl": image = ReadUrl(p.Value, $"{path}.imageUrl", errors); break;
                    case "title":
                        TryReadString(p.Value, $"{path}.title", errors, out title);
                        if (title is { Length: > SiteSettingsConsts.BannerTitleMaxLength })
                        {
                            errors.Add($"{path}.title", $"Dài tối đa {SiteSettingsConsts.BannerTitleMaxLength} ký tự.");
                            title = null;
                        }

                        break;
                    case "linkUrl": link = ReadUrl(p.Value, $"{path}.linkUrl", errors); break;
                }
            }

            if (image is null && !HasError(errors, $"{path}.imageUrl"))
            {
                errors.Add($"{path}.imageUrl", "Banner cần ảnh (URL https).");
            }

            if (ok && image is not null)
            {
                result.Add(new SiteBanner(image, title, link));
            }
        }

        return result;
    }

    private static IReadOnlyList<SiteSocialLink> ReadSocialLinks(JsonElement element, string member, FieldErrors errors)
    {
        var items = ReadArray(element, member, SiteSettingsConsts.SocialLinksMaxCount, "liên kết mạng xã hội", errors);
        var result = new List<SiteSocialLink>();
        for (var i = 0; i < items.Count; i++)
        {
            var path = $"{member}[{i}]";
            var item = items[i];
            if (item.ValueKind != JsonValueKind.Object)
            {
                errors.Add(path, "Mỗi liên kết phải là một đối tượng.");
                continue;
            }

            string? network = null, url = null;
            var ok = RejectUnknownKeys(item, SocialKeys, path, errors);
            foreach (var p in item.EnumerateObject())
            {
                switch (p.Name)
                {
                    case "network":
                        TryReadString(p.Value, $"{path}.network", errors, out network);
                        if (network is { Length: > SiteSettingsConsts.SocialNetworkMaxLength })
                        {
                            errors.Add($"{path}.network", $"Dài tối đa {SiteSettingsConsts.SocialNetworkMaxLength} ký tự.");
                            network = null;
                        }

                        break;
                    case "url": url = ReadUrl(p.Value, $"{path}.url", errors); break;
                }
            }

            if (network is null && !HasError(errors, $"{path}.network"))
            {
                errors.Add($"{path}.network", "Cần tên mạng xã hội.");
            }

            if (url is null && !HasError(errors, $"{path}.url"))
            {
                errors.Add($"{path}.url", "Cần URL https.");
            }

            if (ok && network is not null && url is not null)
            {
                result.Add(new SiteSocialLink(network, url));
            }
        }

        return result;
    }

    private static List<JsonElement> ReadArray(JsonElement element, string member, int max, string noun, FieldErrors errors)
    {
        if (element.ValueKind == JsonValueKind.Null)
        {
            return new List<JsonElement>();
        }

        if (element.ValueKind != JsonValueKind.Array)
        {
            errors.Add(member, "Giá trị phải là mảng.");
            return new List<JsonElement>();
        }

        var items = element.EnumerateArray().ToList();
        if (items.Count > max)
        {
            errors.Add(member, $"Tối đa {max} {noun}.");
        }

        return items;
    }

    private static bool RejectUnknownKeys(JsonElement item, HashSet<string> allowed, string path, FieldErrors errors)
    {
        var ok = true;
        foreach (var p in item.EnumerateObject())
        {
            if (!allowed.Contains(p.Name))
            {
                errors.Add($"{path}.{p.Name}", "Khóa không thuộc schema.");
                ok = false;
            }
        }

        return ok;
    }

    private static bool HasError(FieldErrors errors, string member) => errors.Members.Contains(member);

}