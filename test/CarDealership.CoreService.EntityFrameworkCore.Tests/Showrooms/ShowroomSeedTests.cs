using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CarDealership.CoreService.Settings;
using CarDealership.CoreService.Settings.Seed;
using CarDealership.CoreService.Showrooms.Seed;
using Microsoft.EntityFrameworkCore;
using Shouldly;
using Xunit;

namespace CarDealership.CoreService.Showrooms;

/// <summary>
/// Task 4.16 (Req 25.1–25.3, 25.9): seed Showroom và Website_Setting demo chạy trên dữ liệu THẬT trong <c>seed/demo</c>:
/// idempotent, <c>prod</c> không tạo Showroom, <c>dev</c> thêm 5 Showroom giả, dữ liệu sai thì lỗi to và không ghi gì.
/// </summary>
[Collection(CoreServiceTestConsts.CollectionDefinitionName)]
[Trait("Category", "Integration")]
public class ShowroomSeedTests : AdminTestBase
{
    /// <summary>Thư mục <c>seed/demo</c> của repo (đi ngược từ thư mục chạy test).</summary>
    private static string RepoSeedPath()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "seed", "demo");
            if (File.Exists(Path.Combine(candidate, "showrooms.json")))
            {
                return candidate;
            }
        }

        throw new InvalidOperationException("Không tìm thấy seed/demo/showrooms.json.");
    }

    private Task SeedShowroomsAsync(string? environment, string? dataPath = null) =>
        GetRequiredService<ShowroomSeedContributor>().SeedAsync(new ShowroomSeedOptions
        {
            Environment = environment,
            DataPath = dataPath ?? RepoSeedPath(),
        });

    private Task SeedSettingsAsync(string? environment, string? dataPath = null) =>
        GetRequiredService<SiteSettingsSeedContributor>().SeedAsync(new SiteSettingsSeedOptions
        {
            Environment = environment,
            DataPath = dataPath ?? RepoSeedPath(),
        });

    private Task<int> ShowroomCountAsync() => WithDbAsync(db => db.Showrooms.CountAsync());

    private static string TempSeedDir(string showroomsJson)
    {
        var dir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "seed-" + Guid.NewGuid().ToString("N"))).FullName;
        File.WriteAllText(Path.Combine(dir, "showrooms.json"), showroomsJson);
        return dir;
    }

    [Fact]
    public async Task Demo_creates_the_three_file_showrooms_and_running_again_adds_nothing()
    {
        await SeedShowroomsAsync("demo");
        (await ShowroomCountAsync()).ShouldBe(3);

        await SeedShowroomsAsync("demo");
        await SeedShowroomsAsync("demo");

        (await ShowroomCountAsync()).ShouldBe(3);
        var all = await WithDbAsync(db => db.Showrooms.AsNoTracking().ToListAsync());
        all.ShouldAllBe(s => s.IsDemo && s.Status == ShowroomStatus.Active);
        all.ShouldAllBe(s => s.PhoneNormalized.StartsWith("+84"));
        all.Single(s => s.Name == "Showroom Demo Cầu Giấy").OpeningHours.For(DayOfWeek.Sunday).Closed.ShouldBeTrue();
        all.Single(s => s.Name == "Showroom Demo Quận 1").OpeningHours.For(DayOfWeek.Sunday).Open.ShouldBe(new TimeOnly(9, 0));
    }

    [Fact]
    public async Task Dev_adds_five_fake_showrooms_and_is_idempotent_across_environments()
    {
        await SeedShowroomsAsync("dev");
        (await ShowroomCountAsync()).ShouldBe(8);

        await SeedShowroomsAsync("dev");
        await SeedShowroomsAsync("demo");

        (await ShowroomCountAsync()).ShouldBe(8);
        (await WithDbAsync(db => db.Showrooms.CountAsync(s => s.Name.StartsWith("Showroom Dev")))).ShouldBe(5);
    }

    [Theory]
    [InlineData("prod")]
    [InlineData("PROD")]
    [InlineData(" prod ")]
    [InlineData(null)]
    [InlineData("")]
    public async Task Prod_or_missing_environment_creates_no_showroom_and_no_settings(string? environment)
    {
        await SeedShowroomsAsync(environment);
        await SeedSettingsAsync(environment);

        (await ShowroomCountAsync()).ShouldBe(0);
        (await WithDbAsync(db => db.SiteSettings.CountAsync())).ShouldBe(0);
    }

    [Fact]
    public async Task Unknown_environment_is_an_error_not_a_guess()
    {
        await Should.ThrowAsync<InvalidOperationException>(() => SeedShowroomsAsync("staging"));
        await Should.ThrowAsync<InvalidOperationException>(() => SeedSettingsAsync("staging"));

        (await ShowroomCountAsync()).ShouldBe(0);
    }

    [Fact]
    public async Task Existing_showroom_with_the_same_name_is_kept_untouched_even_when_case_differs()
    {
        await AsAdminAsync(() => GetRequiredService<IShowroomAppService>().CreateAsync(new SaveShowroomInput
        {
            Name = "SHOWROOM DEMO CẦU GIẤY",
            Address = "Địa chỉ do admin sửa",
            Province = "Hà Nội",
            Phone = "0912345678",
            OpeningHours = new[] { "monday", "tuesday", "wednesday", "thursday", "friday", "saturday", "sunday" }
                .Select(d => new DayHoursDto { Day = d, Open = "09:00", Close = "10:00" }).ToList(),
        }));

        await SeedShowroomsAsync("demo");

        (await ShowroomCountAsync()).ShouldBe(3);
        var kept = await WithDbAsync(db => db.Showrooms.AsNoTracking().SingleAsync(s => s.Name == "SHOWROOM DEMO CẦU GIẤY"));
        kept.Address.ShouldBe("Địa chỉ do admin sửa");
        kept.IsDemo.ShouldBeFalse();
    }

    [Fact]
    public async Task Invalid_seed_file_throws_and_writes_nothing()
    {
        var dir = TempSeedDir("""
        { "showrooms": [
          { "name": "Hợp lệ", "address": "A", "province": "P", "phone": "0900000001",
            "openingHours": { "monday": "08:00-17:00", "tuesday": "08:00-17:00", "wednesday": "08:00-17:00", "thursday": "08:00-17:00",
                              "friday": "08:00-17:00", "saturday": "08:00-17:00", "sunday": "closed" } },
          { "name": "Sai", "address": "A", "province": "P", "phone": "123",
            "openingHours": { "monday": "17:00-08:00" } }
        ] }
        """);

        var ex = await Should.ThrowAsync<InvalidOperationException>(() => SeedShowroomsAsync("dev", dir));

        ex.Message.ShouldContain("showrooms[1]");
        ex.Message.ShouldContain("phone");
        (await ShowroomCountAsync()).ShouldBe(0);
    }

    [Fact]
    public async Task Missing_or_malformed_seed_file_is_an_error()
    {
        var empty = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "seed-" + Guid.NewGuid().ToString("N"))).FullName;
        await Should.ThrowAsync<InvalidOperationException>(() => SeedShowroomsAsync("demo", empty));
        await Should.ThrowAsync<InvalidOperationException>(() => SeedShowroomsAsync("demo", TempSeedDir("{ not json")));
        await Should.ThrowAsync<InvalidOperationException>(() => SeedShowroomsAsync("demo", TempSeedDir("""{ "showrooms": [ { "name": "A", "openingHours": { "monday": "soon" } } ] }""")));
        (await ShowroomCountAsync()).ShouldBe(0);
    }

    [Fact]
    public void Repository_seed_file_is_valid_and_dev_fakes_are_valid_and_deterministic()
    {
        ShowroomSeedLoader.Load(RepoSeedPath()).Count.ShouldBe(3);

        var fakes = ShowroomSeedLoader.DevFakes();
        fakes.Count.ShouldBe(5);
        fakes.All(f => !Showroom.Validate(f, out _).Any).ShouldBeTrue();
        fakes.Select(f => f.Name).ShouldBe(ShowroomSeedLoader.DevFakes().Select(f => f.Name));
        fakes.Select(f => f.Name).Distinct().Count().ShouldBe(5);
    }

    [Fact]
    public async Task Settings_seed_creates_the_row_once_and_keeps_later_edits()
    {
        await SeedSettingsAsync("demo");
        var settings = GetRequiredService<ISiteSettingsAppService>();

        var seeded = await AsAdminAsync(() => settings.GetAsync());
        seeded.Values.HomeTitle.ShouldBe("Car Dealership Demo");
        seeded.Values.Hotline.ShouldBe("+84900000100");
        seeded.Values.ContactEmail.ShouldBe("lienhe@example.com");
        seeded.Values.SocialLinks.Count.ShouldBe(1);

        await AsAdminAsync(() => settings.UpdateAsync(new SaveSiteSettingsInput
        {
            Values = System.Text.Json.JsonDocument.Parse("""{ "homeTitle": "Do ContentEditor sửa" }""").RootElement.Clone(),
        }));
        await SeedSettingsAsync("dev");

        (await WithDbAsync(db => db.SiteSettings.CountAsync())).ShouldBe(1);
        (await AsAdminAsync(() => settings.GetAsync())).Values.HomeTitle.ShouldBe("Do ContentEditor sửa");
    }

    [Fact]
    public async Task Public_endpoints_return_the_seeded_showrooms_and_only_public_settings()
    {
        await SeedShowroomsAsync("demo");
        await SeedSettingsAsync("demo");

        var showrooms = await GetRequiredService<IPublicShowroomAppService>().GetListAsync(new PublicShowroomListInput());
        var settings = await GetRequiredService<ISiteSettingsAppService>().GetPublicAsync();

        showrooms.Select(s => s.Name).ShouldBe(new[] { "Showroom Demo Cầu Giấy", "Showroom Demo Hải Châu", "Showroom Demo Quận 1" });
        settings.HomeTitle.ShouldBe("Car Dealership Demo");
        System.Text.Json.JsonSerializer.Serialize(settings).ShouldNotContain("lienhe@example.com");
    }

    [Fact]
    public void Repository_settings_seed_file_passes_the_real_validator()
    {
        SiteSettingsSeedContributor.Load(RepoSeedPath()).Hotline.ShouldBe("+84900000100");
    }
}