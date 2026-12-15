using CarDealership.CoreService.Seed;
using CarDealership.CoreService.Showrooms.Seed;
using Microsoft.Extensions.DependencyInjection;
using Volo.Abp.Modularity;

namespace CarDealership.CoreService.Showrooms;

/// <summary>
/// Module Showrooms (showroom + giờ mở cửa + scope). Bảng dùng tiền tố "shr_".
/// </summary>
public class ShowroomsDomainModule : AbpModule
{
    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        // Seed Demo_Data Showroom: môi trường và thư mục dữ liệu lấy từ biến môi trường (Ngày 111).
        var configuration = context.Services.GetConfiguration();
        Configure<ShowroomSeedOptions>(options =>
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