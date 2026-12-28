using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.BackgroundWorkers;
using Volo.Abp.Mapperly;
using Volo.Abp.Identity;
using Volo.Abp.Modularity;
using Volo.Abp.PermissionManagement;
using Volo.Abp.SettingManagement;
using Microsoft.Extensions.DependencyInjection;

namespace CarDealership.CoreService;

[DependsOn(
    typeof(CoreServiceDomainModule),
    typeof(CoreServiceApplicationContractsModule),
    typeof(AbpIdentityApplicationModule),
    typeof(AbpPermissionManagementApplicationModule),
    typeof(AbpSettingManagementApplicationModule),
    typeof(AbpBackgroundWorkersModule)
    )]
public class CoreServiceApplicationModule : AbpModule
{
    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        context.Services.AddMapperlyObjectMapper<CoreServiceApplicationModule>();

        // Object_Storage cho ảnh xe: đọc mục "ObjectStorage" (biến môi trường ObjectStorage__*). Thiếu cấu hình chỉ lỗi khi dùng.
        Configure<CarDealership.CoreService.Catalog.Images.ImageStorageOptions>(
            context.Services.GetConfiguration().GetSection(CarDealership.CoreService.Catalog.Images.ImageStorageOptions.Section));
    }

    public override async Task OnApplicationInitializationAsync(ApplicationInitializationContext context)
    {
        // Aggregation_Job chạy khi Core_API đang thức (ADR-009); cron GitHub Actions lo phần còn lại. Tắt được bằng Abp BackgroundWorkers:IsEnabled.
        await context.AddBackgroundWorkerAsync<CarDealership.CoreService.Analytics.AnalyticsAggregationWorker>();
    }
}
