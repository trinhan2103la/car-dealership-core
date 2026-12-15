using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using FsCheck;
using FsCheck.Fluent;
using Shouldly;
using Volo.Abp.Validation;
using Xunit;

namespace CarDealership.CoreService.Settings;

/// <summary>
/// Property 20 (task 4.11), phần trên DB thật: payload hợp lệ thì được lưu đúng; payload có bất kỳ khóa sai thì bị từ chối TOÀN BỘ
/// và giá trị đang lưu không đổi, danh sách lỗi đúng bằng tập khóa sai. Số vòng giảm (mỗi vòng là một lần gọi app service có
/// transaction thật); phần phủ rộng 2000 vòng nằm ở <c>SiteSettingsProperties</c> (Domain.Tests).
/// </summary>
[Collection(CoreServiceTestConsts.CollectionDefinitionName)]
[Trait("Category", "Integration")]
public class SiteSettingsStoredValueProperties : AdminTestBase
{
    private ISiteSettingsAppService Settings => GetRequiredService<ISiteSettingsAppService>();

    private sealed record Payload(string Json, HashSet<string> BadKeys);

    private static readonly Gen<Payload> Payloads =
        from title in Gen.Elements("Một", "Hai", new string('x', 120), new string('x', 121))
        from seo in Gen.Elements("Seo", new string('s', 70), new string('s', 71))
        from logo in Gen.Elements("https://cdn.example.com/a.png", "https://cdn.example.com/b.png", "https://cdn.example.com/c.png", "http://cdn.example.com/a.png", "https://cdn.example.com/" + new string('a', 2040))
        from banners in Gen.Elements(0, 3, 5, 6, 8)
        from unknown in Gen.Elements(false, false, false, true)
        select Build(title, seo, logo, banners, unknown);

    private static Payload Build(string title, string seo, string logo, int banners, bool unknown)
    {
        var bad = new HashSet<string>();
        if (title.Length > 120) bad.Add("homeTitle");
        if (seo.Length > 70) bad.Add("seoTitle");
        if (!logo.StartsWith("https://", StringComparison.Ordinal) || logo.Length > 2048) bad.Add("logo");
        if (banners > 5) bad.Add("banners");
        if (unknown) bad.Add("mystery");

        var items = string.Join(",", Enumerable.Range(0, banners).Select(i => $$"""{ "imageUrl": "https://cdn.example.com/{{i}}.webp" }"""));
        var json = $$"""{ "homeTitle": "{{title}}", "seoTitle": "{{seo}}", "logo": "{{logo}}", "banners": [{{items}}]{{(unknown ? ", \"mystery\": 1" : "")}} }""";
        return new Payload(json, bad);
    }

    [Fact]
    public async Task Rejected_payloads_leave_the_stored_value_unchanged_and_accepted_ones_are_stored()
    {
        const string baseline = """{ "homeTitle": "Giá trị nền", "hotline": "0912345678" }""";
        var seeded = await AsAdminAsync(() => Settings.UpdateAsync(new SaveSiteSettingsInput { Values = JsonDocument.Parse(baseline).RootElement.Clone() }));

        // Hai mẫu cố định bảo đảm cả hai nhánh (được nhận / bị từ chối) luôn được chạy, phần còn lại sinh ngẫu nhiên.
        var samples = new[] { Build("Một", "Seo", "https://cdn.example.com/a.png", 2, false), Build("Một", "Seo", "http://x.example.com/a.png", 6, true) }
            .Concat(Gen.Sample(Payloads, 30)).ToList();
        var accepted = 0;
        var rejected = 0;
        foreach (var sample in samples)
        {
            var before = await AsAdminAsync(() => Settings.GetAsync());
            var input = new SaveSiteSettingsInput { Values = JsonDocument.Parse(sample.Json).RootElement.Clone() };

            if (sample.BadKeys.Count == 0)
            {
                var saved = await AsAdminAsync(() => Settings.UpdateAsync(input));
                (await AsAdminAsync(() => Settings.GetAsync())).Values.HomeTitle.ShouldBe(saved.Values.HomeTitle);
                accepted++;
            }
            else
            {
                var ex = await Should.ThrowAsync<AbpValidationException>(() => AsAdminAsync(() => Settings.UpdateAsync(input)));
                ex.ValidationErrors.SelectMany(e => e.MemberNames).Select(m => m.Split('[', '.')[0]).ToHashSet().SetEquals(sample.BadKeys).ShouldBeTrue();

                var after = await AsAdminAsync(() => Settings.GetAsync());
                JsonSerializer.Serialize(after).ShouldBe(JsonSerializer.Serialize(before));
                rejected++;
            }
        }

        accepted.ShouldBeGreaterThan(0);
        rejected.ShouldBeGreaterThan(0);
        seeded.ConcurrencyStamp.ShouldNotBeNullOrEmpty();
    }
}