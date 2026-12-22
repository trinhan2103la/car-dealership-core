using System.Linq;
using System.Threading.Tasks;
using CarDealership.CoreService.Catalog.Brands;
using CarDealership.CoreService.Catalog.CarModels;
using Shouldly;
using Xunit;

namespace CarDealership.CoreService.Catalog;

/// <summary>Danh sách quản trị trả thêm số phiên bản, ảnh cover, thời điểm cập nhật (mẫu xe) và số mẫu xe (hãng).</summary>
[Collection(CoreServiceTestConsts.CollectionDefinitionName)]
[Trait("Category", "Integration")]
public class AdminListExtrasTests : CatalogTestBase
{
    [Fact]
    public async Task Model_list_reports_variant_count_cover_key_and_updated_time()
    {
        var brand = await CreateBrandAsync("Toyota", "toyota");
        var withStuff = await CreateModelAsync(brand.Id, "Vios", "vios");
        var empty = await CreateModelAsync(brand.Id, "Camry", "camry");
        await AddPublishedVariantAsync(withStuff.Id);
        await AddPublishedVariantAsync(withStuff.Id, VariantInput(name: "1.5E"));
        await AddImageAsync(withStuff.Id, cover: true);

        var page = await AsAdminAsync(() => CarModels.GetListAsync(new CarModelListInput { PageSize = 50 }));

        var a = page.Items.Single(i => i.Id == withStuff.Id);
        a.VariantCount.ShouldBe(2);
        a.CoverStorageKey.ShouldNotBeNullOrEmpty();
        a.UpdatedAt.ShouldBeGreaterThan(default);
        var b = page.Items.Single(i => i.Id == empty.Id);
        b.VariantCount.ShouldBe(0);
        b.CoverStorageKey.ShouldBeNull();
    }

    [Fact]
    public async Task Brand_list_reports_model_count_per_brand_but_single_get_does_not()
    {
        var toyota = await CreateBrandAsync("Toyota", "toyota");
        var honda = await CreateBrandAsync("Honda", "honda");
        await CreateModelAsync(toyota.Id, "Vios", "vios");
        await CreateModelAsync(toyota.Id, "Camry", "camry");

        var page = await AsAdminAsync(() => Brands.GetListAsync(new BrandListInput { PageSize = 50 }));

        page.Items.Single(i => i.Id == toyota.Id).CarModelCount.ShouldBe(2);
        page.Items.Single(i => i.Id == honda.Id).CarModelCount.ShouldBe(0);
        (await AsAdminAsync(() => Brands.GetAsync(toyota.Id))).CarModelCount.ShouldBeNull();
    }
}
