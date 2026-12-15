using System;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Threading.Tasks;
using CarDealership.CoreService.Audit;
using CarDealership.CoreService.Identity.Permissions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Shouldly;
using Volo.Abp.Data;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Validation;
using Xunit;

namespace CarDealership.CoreService.Settings;

/// <summary>
/// Task 4.10 (Req 16.2–16.5, 16.9–16.11, 17.2): lưu toàn bộ hoặc không gì, đúng một Audit_Log khi có thay đổi, không audit khi
/// không đổi/bị từ chối, bản công khai không chứa khóa ẩn kể cả null. (403 kiểm ở HttpApi.Tests với pipeline thật.)
/// </summary>
[Collection(CoreServiceTestConsts.CollectionDefinitionName)]
[Trait("Category", "Integration")]
public class SiteSettingsAppServiceTests : AdminTestBase
{
    private ISiteSettingsAppService Settings => GetRequiredService<ISiteSettingsAppService>();

    private static SaveSiteSettingsInput Input(string json, string? stamp = null) => new()
    {
        Values = JsonDocument.Parse(json).RootElement.Clone(),
        ConcurrencyStamp = stamp,
    };

    private Task<SiteSettingsDto> SaveAsync(string json, string? stamp = null) =>
        AsAdminAsync(() => Settings.UpdateAsync(Input(json, stamp)));

    private Task<int> RowCountAsync() => WithDbAsync(db => db.SiteSettings.CountAsync());

    private Task<int> AuditCountAsync() =>
        AuditEntriesAsync(entityType: SiteSettingsConsts.EntityType).ContinueWith(t => t.Result.Count);

    private const string Valid = """
    {
      "homeTitle": "Đại lý xe", "hotline": "091.234.5678", "contactEmail": "internal@example.com",
      "banners": [ { "imageUrl": "https://cdn.example.com/b1.webp" } ],
      "socialLinks": [ { "network": "facebook", "url": "https://facebook.com/x" } ]
    }
    """;

    [Fact]
    public async Task Get_before_any_save_returns_empty_values_without_stamp()
    {
        var dto = await AsAdminAsync(() => Settings.GetAsync());

        dto.ConcurrencyStamp.ShouldBeNull();
        dto.Values.HomeTitle.ShouldBeNull();
        dto.Values.Banners.ShouldBeEmpty();
        (await RowCountAsync()).ShouldBe(0);
    }

    [Fact]
    public async Task Save_stores_normalized_values_and_returns_them_with_a_stamp()
    {
        var saved = await SaveAsync(Valid);

        saved.Values.Hotline.ShouldBe("+84912345678");
        saved.Values.Banners.Single().ImageUrl.ShouldBe("https://cdn.example.com/b1.webp");
        saved.ConcurrencyStamp.ShouldNotBeNullOrEmpty();
        var loaded = await AsAdminAsync(() => Settings.GetAsync());
        loaded.Values.ContactEmail.ShouldBe("internal@example.com");
        loaded.Values.SocialLinks.Single().Network.ShouldBe("facebook");
        (await RowCountAsync()).ShouldBe(1);
    }

    [Fact]
    public async Task Save_replaces_everything_so_absent_keys_become_unset()
    {
        await SaveAsync(Valid);

        var second = await SaveAsync("""{ "seoTitle": "Chỉ còn SEO" }""");

        second.Values.SeoTitle.ShouldBe("Chỉ còn SEO");
        second.Values.HomeTitle.ShouldBeNull();
        second.Values.Banners.ShouldBeEmpty();
        (await RowCountAsync()).ShouldBe(1);
    }

    [Fact]
    public async Task Unknown_key_rejects_everything_keeps_old_values_and_writes_no_audit()
    {
        await SaveAsync("""{ "homeTitle": "Giữ nguyên" }""");
        var auditBefore = await AuditCountAsync();

        var ex = await Should.ThrowAsync<AbpValidationException>(() => SaveAsync("""{ "homeTitle": "Mới", "theme": "dark" }"""));

        ex.ValidationErrors.SelectMany(e => e.MemberNames).ShouldBe(new[] { "theme" });
        (await AsAdminAsync(() => Settings.GetAsync())).Values.HomeTitle.ShouldBe("Giữ nguyên");
        (await AuditCountAsync()).ShouldBe(auditBefore);
    }

    [Fact]
    public async Task Every_bad_key_is_listed_and_nothing_is_written_when_the_row_does_not_exist_yet()
    {
        var json = $$"""
        { "logo": "http://insecure.example.com/a.png", "seoTitle": "{{new string('x', 71)}}", "hotline": "1",
          "banners": [ {}, {}, {}, {}, {}, {} ] }
        """;

        var ex = await Should.ThrowAsync<AbpValidationException>(() => SaveAsync(json));

        ex.ValidationErrors.SelectMany(e => e.MemberNames).Select(m => m.Split('[', '.')[0]).Distinct().OrderBy(m => m)
            .ShouldBe(new[] { "banners", "hotline", "logo", "seoTitle" });
        (await RowCountAsync()).ShouldBe(0);
        (await AuditCountAsync()).ShouldBe(0);
    }

    [Fact]
    public async Task Banner_and_social_link_boundaries_5_6_and_10_11()
    {
        string Banners(int n) => "[" + string.Join(",", Enumerable.Range(0, n).Select(i => $$"""{ "imageUrl": "https://cdn.example.com/{{i}}.webp" }""")) + "]";
        string Links(int n) => "[" + string.Join(",", Enumerable.Range(0, n).Select(i => $$"""{ "network": "n{{i}}", "url": "https://s.example.com/{{i}}" }""")) + "]";

        (await SaveAsync($$"""{ "banners": {{Banners(5)}}, "socialLinks": {{Links(10)}} }""")).Values.Banners.Count.ShouldBe(5);
        await Should.ThrowAsync<AbpValidationException>(() => SaveAsync($$"""{ "banners": {{Banners(6)}} }"""));
        await Should.ThrowAsync<AbpValidationException>(() => SaveAsync($$"""{ "socialLinks": {{Links(11)}} }"""));
        (await AsAdminAsync(() => Settings.GetAsync())).Values.Banners.Count.ShouldBe(5);
    }

    [Fact]
    public async Task A_change_writes_exactly_one_audit_entry_listing_only_changed_keys_with_before_and_after()
    {
        await SaveAsync("""{ "homeTitle": "Cũ", "seoTitle": "Giữ" }""");

        await SaveAsync("""{ "homeTitle": "Mới", "seoTitle": "Giữ", "hotline": "0912345678" }""");

        var entries = await AuditEntriesAsync(entityType: SiteSettingsConsts.EntityType);
        entries.Count.ShouldBe(2);
        var last = entries[1];
        last.Action.ShouldBe(AuditActions.Update);
        last.ActorId.ShouldBe(ActorId);
        last.CorrelationId.ShouldBe("test-cid");
        var changes = JsonDocument.Parse(last.Changes).RootElement.EnumerateArray().ToList();
        changes.Select(c => c.GetProperty("field").GetString()).OrderBy(f => f).ShouldBe(new[] { "homeTitle", "hotline" });
        var title = changes.Single(c => c.GetProperty("field").GetString() == "homeTitle");
        title.GetProperty("before").GetString().ShouldBe("Cũ");
        title.GetProperty("after").GetString().ShouldBe("Mới");
    }

    [Fact]
    public async Task Saving_identical_values_writes_no_audit_and_keeps_the_stamp()
    {
        var first = await SaveAsync(Valid);
        var auditAfterFirst = await AuditCountAsync();

        var second = await SaveAsync(Valid);

        (await AuditCountAsync()).ShouldBe(auditAfterFirst);
        second.ConcurrencyStamp.ShouldBe(first.ConcurrencyStamp);
    }

    [Fact]
    public async Task Saving_an_empty_object_when_nothing_is_stored_writes_nothing()
    {
        await SaveAsync("{}");

        (await RowCountAsync()).ShouldBe(0);
        (await AuditCountAsync()).ShouldBe(0);
    }

    [Fact]
    public async Task Stale_concurrency_stamp_is_409_and_values_are_unchanged()
    {
        var first = await SaveAsync("""{ "homeTitle": "Một" }""");
        var second = await SaveAsync("""{ "homeTitle": "Hai" }""", first.ConcurrencyStamp);

        await Should.ThrowAsync<AbpDbConcurrencyException>(() => SaveAsync("""{ "homeTitle": "Ba" }""", first.ConcurrencyStamp));

        (await AsAdminAsync(() => Settings.GetAsync())).Values.HomeTitle.ShouldBe("Hai");
        (await SaveAsync("""{ "homeTitle": "Ba" }""", second.ConcurrencyStamp)).Values.HomeTitle.ShouldBe("Ba");
    }

    [Fact]
    public async Task Audit_failure_rolls_the_settings_back()
    {
        await SaveAsync("""{ "homeTitle": "Cũ" }""");
        FaultSwitch.FailWrites = true;

        await Should.ThrowAsync<InvalidOperationException>(() => SaveAsync("""{ "homeTitle": "Mới" }"""));

        FaultSwitch.FailWrites = false;
        (await AsAdminAsync(() => Settings.GetAsync())).Values.HomeTitle.ShouldBe("Cũ");
    }

    [Fact]
    public async Task Public_view_has_only_public_keys_and_hidden_keys_are_absent_even_when_null()
    {
        await SaveAsync(Valid);

        var json = JsonSerializer.Serialize(await Settings.GetPublicAsync(), new JsonSerializerOptions(JsonSerializerDefaults.Web));

        var names = JsonDocument.Parse(json).RootElement.EnumerateObject().Select(p => p.Name).ToList();
        names.ShouldBeSubsetOf(SiteSettingsSchema.PublicNames);
        names.ShouldNotContain("contactEmail");
        json.ShouldNotContain("internal@example.com");
        json.ShouldNotContain("null");
        names.ShouldContain("homeTitle");
        names.ShouldContain("hotline");
    }

    [Fact]
    public async Task Public_view_with_nothing_stored_is_empty_lists_only()
    {
        var json = JsonSerializer.Serialize(await Settings.GetPublicAsync(), new JsonSerializerOptions(JsonSerializerDefaults.Web));

        JsonDocument.Parse(json).RootElement.EnumerateObject().Select(p => p.Name).OrderBy(n => n)
            .ShouldBe(new[] { "banners", "socialLinks" });
    }

    [Fact]
    public void Public_dto_declares_exactly_the_public_keys_of_the_schema()
    {
        typeof(PublicSiteSettingsDto).GetProperties()
            .Select(p => char.ToLowerInvariant(p.Name[0]) + p.Name[1..])
            .ToHashSet().SetEquals(SiteSettingsSchema.PublicNames).ShouldBeTrue();
        typeof(SiteSettingsValuesDto).GetProperties()
            .Select(p => char.ToLowerInvariant(p.Name[0]) + p.Name[1..])
            .ToHashSet().SetEquals(SiteSettingsSchema.Names).ShouldBeTrue();
    }

    [Fact]
    public void Admin_read_and_write_require_settings_manage_and_public_read_does_not()
    {
        var type = typeof(SiteSettingsAppService);
        foreach (var name in new[] { nameof(SiteSettingsAppService.GetAsync), nameof(SiteSettingsAppService.UpdateAsync) })
        {
            type.GetMethod(name)!.GetCustomAttribute<AuthorizeAttribute>()!.Policy.ShouldBe(AppPermissions.SettingsManage);
        }

        type.GetMethod(nameof(SiteSettingsAppService.GetPublicAsync))!.GetCustomAttribute<AuthorizeAttribute>().ShouldBeNull();
        type.GetCustomAttribute<AuthorizeAttribute>().ShouldBeNull();
    }
}