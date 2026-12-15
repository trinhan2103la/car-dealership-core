using CarDealership.CoreService.Seed;
using CarDealership.CoreService.Settings.Seed;
using Microsoft.Extensions.DependencyInjection;
using Volo.Abp.Modularity;

namespace CarDealership.CoreService.Settings;

/// <summary>
/// Module Settings (Website_Setting schema cố định). Bảng dùng tiền tố "set_".
/// Lưu ý: KHÁC với module ABP SettingManagement có sẵn.
/// </summary>
public class SettingsDomainModule : AbpModule
{
    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        // Seed Website_Setting demo: môi trường và thư mục dữ liệu lấy từ biến môi trường (Ngày 111).
        var configuration = context.Services.GetConfiguration();
        Configure<SiteSettingsSeedOptions>(options =>
        {
            options.Environment = configuration[SeedEnvironment.Variable];
            var path = configuration[SeedEnvironment.DataPathVariable];
            if (!string.IsNullOrWhiteSpace(path))
            {
                options.DataPath = path;
            }
        });
    }
}