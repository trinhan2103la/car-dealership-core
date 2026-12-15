using System;
using System.Linq;
using System.Text;
using System.Text.Json;
using Shouldly;
using Volo.Abp.Validation;
using Xunit;

namespace CarDealership.CoreService.Settings;

/// <summary>Task 4.9 (Req 16.1–16.4): schema cố định, validator có kiểu gom mọi lỗi theo từng khóa.</summary>
public class SiteSettingsValidatorTests
{
    private static JsonElement Json(string json) => JsonDocument.Parse(json).RootElement.Clone();

    private static SiteSettingsValidationResult Validate(string json) => SiteSettingsValidator.Validate(Json(json));

    private static string[] Members(SiteSettingsValidationResult result) =>
        result.Errors.Members.OrderBy(m => m, StringComparer.Ordinal).ToArray();

    private static string Url(int totalLength)
    {
        var prefix = "https://example.com/";
        return prefix + new string('a', totalLength - prefix.Length);
    }

    [Fact]
    public void Empty_object_is_valid_and_means_nothing_set()
    {
        var result = Validate("{}");

        result.IsValid.ShouldBeTrue();
        result.Value!.Logo.ShouldBeNull();
        result.Value.Banners.ShouldBeEmpty();
        result.Value.SocialLinks.ShouldBeEmpty();
    }

    [Fact]
    public void Full_valid_payload_is_normalized()
    {
        var json = $$"""
        {
          "logo": " https://cdn.example.com/logo.png ",
          "favicon": "https://cdn.example.com/favicon.ico",
          "banners": [ { "imageUrl": "https://cdn.example.com/b1.webp", "title": " Khuyến mãi ", "linkUrl": "https://example.com/km" } ],
          "homeTitle": " Đại lý xe  ",
          "homeDescription": "Mô tả",
          "hotline": "091.234.5678",
          "contactEmail": "lienhe@example.com",
          "companyAddress": "123 Xuân Thủy, Hà Nội",
          "socialLinks": [ { "network": "facebook", "url": "https://facebook.com/daily" } ],
          "seoTitle": "SEO",
          "seoDescription": "SEO mô tả"
        }
        """;

        var value = SiteSettingsValidator.ValidateOrThrow(Json(json));

        value.Logo.ShouldBe("https://cdn.example.com/logo.png");
        value.HomeTitle.ShouldBe("Đại lý xe");
        value.Hotline.ShouldBe("+84912345678");
        value.Banners.Single().Title.ShouldBe("Khuyến mãi");
        value.SocialLinks.Single().Network.ShouldBe("facebook");
        value.ContactEmail.ShouldBe("lienhe@example.com");
    }

    [Fact]
    public void Blank_strings_and_nulls_mean_not_set()
    {
        var value = SiteSettingsValidator.ValidateOrThrow(Json("""{ "logo": "  ", "homeTitle": null, "hotline": "", "banners": null }"""));

        value.Logo.ShouldBeNull();
        value.HomeTitle.ShouldBeNull();
        value.Hotline.ShouldBeNull();
        value.Banners.ShouldBeEmpty();
    }

    [Fact]
    public void Unknown_key_rejects_the_whole_payload()
    {
        var result = Validate("""{ "homeTitle": "ok", "theme": "dark", "adminPassword": "x" }""");

        result.IsValid.ShouldBeFalse();
        result.Value.ShouldBeNull();
        Members(result).ShouldBe(new[] { "adminPassword", "theme" });
    }

    [Fact]
    public void Duplicate_key_is_rejected()
    {
        Members(Validate("""{ "homeTitle": "a", "homeTitle": "b" }""")).ShouldBe(new[] { "homeTitle" });
    }

    [Theory]
    [InlineData("""[]""")]
    [InlineData("\"text\"")]
    [InlineData("""12""")]
    public void Non_object_root_is_rejected(string json)
    {
        Members(Validate(json)).ShouldBe(new[] { "values" });
    }

    [Fact]
    public void Missing_values_is_rejected()
    {
        var result = SiteSettingsValidator.Validate(null);

        result.IsValid.ShouldBeFalse();
        Members(result).ShouldBe(new[] { "values" });
    }

    [Theory]
    [InlineData("http://example.com/logo.png")]
    [InlineData("ftp://example.com/logo.png")]
    [InlineData("example.com/logo.png")]
    [InlineData("https://")]
    [InlineData("https://exa mple.com")]
    [InlineData("javascript:alert(1)")]
    public void Non_https_or_malformed_url_is_rejected(string url)
    {
        Members(Validate($$"""{ "logo": {{JsonSerializer.Serialize(url)}} }""")).ShouldBe(new[] { "logo" });
    }

    [Fact]
    public void Url_length_boundary_2048()
    {
        Validate($$"""{ "favicon": "{{Url(2048)}}" }""").IsValid.ShouldBeTrue();
        Members(Validate($$"""{ "favicon": "{{Url(2049)}}" }""")).ShouldBe(new[] { "favicon" });
    }

    [Theory]
    [InlineData("homeTitle", 120)]
    [InlineData("homeDescription", 500)]
    [InlineData("companyAddress", 300)]
    [InlineData("seoTitle", 70)]
    [InlineData("seoDescription", 160)]
    public void Text_length_boundary(string key, int max)
    {
        Validate($$"""{ "{{key}}": "{{new string('x', max)}}" }""").IsValid.ShouldBeTrue();
        Members(Validate($$"""{ "{{key}}": "{{new string('x', max + 1)}}" }""")).ShouldBe(new[] { key });
    }

    [Fact]
    public void Text_length_is_measured_after_trim()
    {
        Validate($$"""{ "seoTitle": "  {{new string('x', 70)}}  " }""").IsValid.ShouldBeTrue();
    }

    [Theory]
    [InlineData("homeTitle")]
    [InlineData("logo")]
    [InlineData("hotline")]
    [InlineData("contactEmail")]
    public void Wrong_json_type_is_rejected(string key)
    {
        Members(Validate($$"""{ "{{key}}": 123 }""")).ShouldBe(new[] { key });
        Members(Validate($$"""{ "{{key}}": true }""")).ShouldBe(new[] { key });
    }

    [Theory]
    [InlineData("not-an-email")]
    [InlineData("a@b")]
    [InlineData("a b@c.vn")]
    [InlineData("@c.vn")]
    public void Invalid_email_is_rejected(string email)
    {
        Members(Validate($$"""{ "contactEmail": "{{email}}" }""")).ShouldBe(new[] { "contactEmail" });
    }

    [Fact]
    public void Email_longer_than_254_is_rejected()
    {
        var email = new string('a', 60) + "@" + new string('b', 190) + ".com";

        Members(Validate($$"""{ "contactEmail": "{{email}}" }""")).ShouldBe(new[] { "contactEmail" });
    }

    [Theory]
    [InlineData("123")]
    [InlineData("091234567")]
    [InlineData("abc")]
    public void Invalid_hotline_is_rejected(string hotline)
    {
        Members(Validate($$"""{ "hotline": "{{hotline}}" }""")).ShouldBe(new[] { "hotline" });
    }

    private static string Banners(int count) =>
        "[" + string.Join(",", Enumerable.Range(0, count).Select(i => $$"""{ "imageUrl": "https://cdn.example.com/{{i}}.webp" }""")) + "]";

    [Fact]
    public void Banner_count_boundary_5_and_6()
    {
        Validate($$"""{ "banners": {{Banners(5)}} }""").IsValid.ShouldBeTrue();
        Validate($$"""{ "banners": {{Banners(0)}} }""").IsValid.ShouldBeTrue();
        Members(Validate($$"""{ "banners": {{Banners(6)}} }""")).ShouldBe(new[] { "banners" });
    }

    [Fact]
    public void Banner_item_errors_are_reported_per_element_and_field()
    {
        var result = Validate("""
        { "banners": [
            { "imageUrl": "https://ok.example.com/a.png" },
            { "title": "thiếu ảnh" },
            { "imageUrl": "http://insecure.example.com/b.png", "linkUrl": "not a url", "extra": 1 }
        ] }
        """);

        Members(result).ShouldBe(new[]
        {
            "banners[1].imageUrl", "banners[2].extra", "banners[2].imageUrl", "banners[2].linkUrl",
        });
    }

    [Fact]
    public void Banner_title_over_120_is_rejected_and_non_object_item_too()
    {
        var tooLong = new string('t', 121);

        Members(Validate($$"""{ "banners": [ { "imageUrl": "https://a.example.com/x.png", "title": "{{tooLong}}" } ] }""")).ShouldBe(new[] { "banners[0].title" });
        Members(Validate("""{ "banners": [ "x" ] }""")).ShouldBe(new[] { "banners[0]" });
        Members(Validate("""{ "banners": {} }""")).ShouldBe(new[] { "banners" });
    }

    private static string Socials(int count) =>
        "[" + string.Join(",", Enumerable.Range(0, count).Select(i => $$"""{ "network": "n{{i}}", "url": "https://social.example.com/{{i}}" }""")) + "]";

    [Fact]
    public void Social_link_count_boundary_10_and_11()
    {
        Validate($$"""{ "socialLinks": {{Socials(10)}} }""").IsValid.ShouldBeTrue();
        Members(Validate($$"""{ "socialLinks": {{Socials(11)}} }""")).ShouldBe(new[] { "socialLinks" });
    }

    [Fact]
    public void Social_link_needs_network_and_https_url()
    {
        Members(Validate("""{ "socialLinks": [ { "url": "http://x.example.com" }, { "network": "zalo" } ] }""")).ShouldBe(new[]
        {
            "socialLinks[0].network", "socialLinks[0].url", "socialLinks[1].url",
        });
    }

    [Fact]
    public void Every_bad_key_is_reported_in_one_validation_exception()
    {
        var json = $$"""
        {
          "logo": "http://x.example.com/a.png",
          "homeTitle": "{{new string('x', 121)}}",
          "hotline": "12",
          "contactEmail": "bad",
          "banners": {{Banners(6)}},
          "mystery": 1
        }
        """;

        var ex = Should.Throw<AbpValidationException>(() => SiteSettingsValidator.ValidateOrThrow(Json(json)));

        ex.ValidationErrors.SelectMany(e => e.MemberNames).OrderBy(m => m, StringComparer.Ordinal)
            .ShouldBe(new[] { "banners", "contactEmail", "homeTitle", "hotline", "logo", "mystery" });
    }

    [Fact]
    public void Schema_has_exactly_the_eleven_keys_of_requirement_16_1_and_only_email_is_non_public()
    {
        SiteSettingsSchema.Names.OrderBy(n => n, StringComparer.Ordinal).ShouldBe(new[]
        {
            "banners", "companyAddress", "contactEmail", "favicon", "homeDescription", "homeTitle", "hotline", "logo",
            "seoDescription", "seoTitle", "socialLinks",
        });
        SiteSettingsSchema.NonPublicNames.ShouldBe(new[] { "contactEmail" });
    }

    [Fact]
    public void Stored_json_roundtrips_and_rejects_unknown_members()
    {
        var value = SiteSettingsValidator.ValidateOrThrow(Json("""{ "homeTitle": "T", "banners": [ { "imageUrl": "https://a.example.com/x.png" } ] }"""));

        SiteSettingsJson.Read(SiteSettingsJson.Write(value)).HomeTitle.ShouldBe("T");
        SiteSettingsJson.Read(SiteSettingsJson.Write(value)).Banners.Count.ShouldBe(1);
        Should.Throw<JsonException>(() => SiteSettingsJson.Read("""{ "homeTitle": "T", "theme": "dark" }"""));
    }
}