using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CarDealership.CoreService.Catalog.Public;
using FsCheck;
using FsCheck.Fluent;
using Shouldly;
using Xunit;

namespace CarDealership.CoreService.Catalog.Properties;

/// <summary>
/// Property 9 (task 9.5, Req 2.5, 2.6, 2.7): hợp đồng phân trang của danh sách xe công khai trên PostgreSQL THẬT.
/// Với <c>totalItems ≥ 0</c>, <c>pageSize ∈ [1, 48]</c>, <c>page ≥ 1</c>:
/// <c>totalPages = ceil(totalItems / pageSize)</c>; số mục = <c>clamp(totalItems − (page − 1) × pageSize, 0, pageSize)</c>;
/// <c>page &gt; totalPages</c> trả rỗng nhưng vẫn đúng <c>totalItems</c>; ghép mọi trang ra đúng tập kết quả, không trùng, không sót.
///
/// Lệch kế hoạch: kế hoạch đặt test ở <c>packages/contracts</c> (fast-check) cho "helper phân trang", nhưng phân trang chỉ
/// được tính ở Core_API (<see cref="PublicCatalogAppService"/>), web không có helper nào; nên property chạy trên code thật.
/// Một lần seed (Brand A 25 mẫu, Brand B 7 mẫu); <c>totalItems</c> thay đổi qua bộ lọc Brand/từ khóa: 0, 7, 25, 32.
/// FsCheck chỉ dùng để SINH (page, pageSize, bộ lọc); khi lệch, thông báo in đủ kịch bản để tái hiện.
/// </summary>
[Collection(CoreServiceTestConsts.CollectionDefinitionName)]
[Trait("Category", "Integration")]
public class PaginationContractProperties : CatalogTestBase
{
    private const int Rounds = 150;

    private IPublicCatalogAppService Public => GetRequiredService<IPublicCatalogAppService>();

    private Task<PublicCarListDto> SearchAsync(PublicCarModelListInput input) =>
        AsAdminAsync(() => Public.GetCarModelsAsync(input));

    public sealed record Scenario(string Filter, int PageSize, int Page);

    private static readonly string[] Filters = { "all", "a", "b", "none" };

    private static PublicCarModelListInput InputFor(string filter, int pageSize, int page)
    {
        var input = new PublicCarModelListInput { PageSize = pageSize, Page = page, Sort = "name_asc" };
        switch (filter)
        {
            case "a": input.Brand = new() { "hang-a" }; break;
            case "b": input.Brand = new() { "hang-b" }; break;
            case "none": input.Q = "khongcomauxenao"; break;
        }
        return input;
    }

    [Fact]
    public async Task Pagination_contract_holds_for_generated_page_and_page_size()
    {
        var brandA = await CreateBrandAsync("Hãng A", "hang-a");
        var brandB = await CreateBrandAsync("Hãng B", "hang-b");
        for (var i = 0; i < 25; i++)
        {
            await CreatePublishedModelAsync($"A{i:D2} Mẫu", brandA);
        }
        for (var i = 0; i < 7; i++)
        {
            await CreatePublishedModelAsync($"B{i:D2} Mẫu", brandB);
        }
        var expectedTotal = new Dictionary<string, int> { ["all"] = 32, ["a"] = 25, ["b"] = 7, ["none"] = 0 };

        // Tập kết quả đầy đủ (một trang 48 chứa hết) làm tham chiếu thứ tự.
        var full = new Dictionary<string, List<string>>();
        foreach (var f in Filters)
        {
            full[f] = (await SearchAsync(InputFor(f, 48, 1))).Items.Select(x => x.Slug).ToList();
            full[f].Count.ShouldBe(expectedTotal[f], $"filter={f}");
        }

        var gen =
            from filter in Gen.Elements(Filters)
            from pageSize in Gen.Frequency((3, Gen.Choose(1, 12)), (1, Gen.Choose(13, 48)), (1, Gen.Elements(1, 7, 25, 32, 48)))
            from page in Gen.Frequency((4, Gen.Choose(1, 8)), (1, Gen.Choose(9, 40)))
            select new Scenario(filter, pageSize, page);

        foreach (var s in gen.Sample(Rounds, 20))
        {
            var total = expectedTotal[s.Filter];
            var result = await SearchAsync(InputFor(s.Filter, s.PageSize, s.Page));
            var expectedPages = (total + s.PageSize - 1) / s.PageSize;
            var expectedCount = Math.Clamp(total - (s.Page - 1) * s.PageSize, 0, s.PageSize);
            var why = $"kịch bản {s}";

            result.TotalItems.ShouldBe(total, why);
            result.TotalPages.ShouldBe(expectedPages, why);
            result.Page.ShouldBe(s.Page, why);
            result.PageSize.ShouldBe(s.PageSize, why);
            result.Items.Count.ShouldBe(expectedCount, why);
            if (s.Page > expectedPages)
            {
                result.Items.ShouldBeEmpty(why);
            }
            result.Items.Select(x => x.Slug)
                .ShouldBe(full[s.Filter].Skip((s.Page - 1) * s.PageSize).Take(s.PageSize), why);
        }

        // Ghép mọi trang: đúng tập kết quả, không trùng, không sót, với vài pageSize sinh ngẫu nhiên.
        foreach (var pageSize in Gen.Choose(1, 48).Sample(8, 48).Append(1).Append(32))
        {
            var seen = new List<string>();
            var pages = (32 + pageSize - 1) / pageSize;
            for (var page = 1; page <= pages + 1; page++)
            {
                seen.AddRange((await SearchAsync(InputFor("all", pageSize, page))).Items.Select(x => x.Slug));
            }
            seen.ShouldBe(full["all"], $"pageSize={pageSize}");
        }
    }
}
