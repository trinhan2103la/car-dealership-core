using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using FsCheck;
using FsCheck.Fluent;
using Shouldly;
using Xunit;

namespace CarDealership.CoreService.Settings.Properties;

/// <summary>
/// Property 21 (task 4.12, Req 16.9, 16.8): phép chiếu công khai CHỈ chứa khóa có cờ công khai và KHÔNG chứa khóa không công
/// khai dưới bất kỳ dạng nào, kể cả khi giá trị là null. Kiểm trên JSON đã serialize (đúng thứ trả ra Public_Website).
/// </summary>
public class SiteSettingsPublicProjectionProperties
{
    private static Config Runs(int n) => Config.QuickThrowOnFailure.WithMaxTest(n);

    private static Gen<string?> MaybeString(int max) => Gen.Frequency(
        (1, Gen.Constant<string?>(null)),
        (3, from n in Gen.Choose(1, max) select (string?)new string('v', n)));

    private static readonly Gen<SiteSettings> Settings =
        from logo in MaybeString(40)
        from favicon in MaybeString(40)
        from homeTitle in MaybeString(40)
        from homeDescription in MaybeString(40)
        from hotline in MaybeString(15)
        from email in Gen.Frequency((1, Gen.Constant<string?>(null)), (3, from g in Gen.Choose(0, 1_000_000) select (string?)$"private-{g}@internal.example"))
        from address in MaybeString(40)
        from seoTitle in MaybeString(40)
        from seoDescription in MaybeString(40)
        from banners in Gen.Choose(0, 5)
        from links in Gen.Choose(0, 10)
        select new SiteSettings
        {
            Logo = logo,
            Favicon = favicon,
            HomeTitle = homeTitle,
            HomeDescription = homeDescription,
            Hotline = hotline,
            ContactEmail = email,
            CompanyAddress = address,
            SeoTitle = seoTitle,
            SeoDescription = seoDescription,
            Banners = Enumerable.Range(0, banners).Select(i => new SiteBanner($"https://cdn.example.com/{i}.webp", null, null)).ToList(),
            SocialLinks = Enumerable.Range(0, links).Select(i => new SiteSocialLink($"n{i}", $"https://social.example.com/{i}")).ToList(),
        };

    [Fact]
    public void Projection_contains_only_public_keys_and_never_a_non_public_key()
    {
        Check.One(Runs(2000), Prop.ForAll(Settings.ToArbitrary(), settings =>
        {
            var json = SiteSettingsJson.WritePublic(settings.PublicProjection());
            var names = JsonDocument.Parse(json).RootElement.EnumerateObject().Select(p => p.Name).ToList();

            var onlyPublic = names.All(SiteSettingsSchema.PublicNames.Contains);
            var noHidden = SiteSettingsSchema.NonPublicNames.All(hidden =>
                !names.Contains(hidden) && !json.Contains($"\"{hidden}\"", StringComparison.Ordinal));
            var valueDoesNotLeak = settings.ContactEmail is null || !json.Contains(settings.ContactEmail, StringComparison.Ordinal);
            var nullsAbsent = JsonDocument.Parse(json).RootElement.EnumerateObject().All(p => p.Value.ValueKind != JsonValueKind.Null);

            return onlyPublic && noHidden && valueDoesNotLeak && nullsAbsent;
        }));
    }

    [Fact]
    public void Even_with_every_non_public_key_set_the_projection_has_no_trace_of_it()
    {
        var settings = new SiteSettings { ContactEmail = "top-secret@internal.example", HomeTitle = "T" };

        var json = SiteSettingsJson.WritePublic(settings.PublicProjection());

        json.ShouldNotContain("contactEmail");
        json.ShouldNotContain("top-secret");
        json.ShouldContain("homeTitle");
    }

    private static HashSet<string> JsonNames(Type type) =>
        type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Select(p => p.GetCustomAttribute<JsonPropertyNameAttribute>()!.Name)
            .ToHashSet(StringComparer.Ordinal);

    [Fact]
    public void Public_type_declares_exactly_the_public_keys_of_the_schema()
    {
        JsonNames(typeof(PublicSiteSettings)).SetEquals(SiteSettingsSchema.PublicNames).ShouldBeTrue();
        JsonNames(typeof(SiteSettings)).SetEquals(SiteSettingsSchema.Names).ShouldBeTrue();
    }
}