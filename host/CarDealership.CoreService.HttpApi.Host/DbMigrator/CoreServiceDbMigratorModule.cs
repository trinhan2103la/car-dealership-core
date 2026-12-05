using Microsoft.Extensions.DependencyInjection;
using Volo.Abp.Autofac;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Modularity;
using CarDealership.CoreService.EntityFrameworkCore;

namespace CarDealership.CoreService.DbMigrator;

/// <summary>
/// Module tối giản cho chế độ <c>--migrate</c> của host: chỉ cần EF Core, Application (S3ImageStorage cho seed catalog demo)
/// và DbContext migrations. Không kéo module HTTP nên không đòi EDGE_KEY / SERVICE_JWT_PUBLIC_KEY.
/// </summary>
[DependsOn(
    typeof(AbpAutofacModule),
    typeof(CoreServiceEntityFrameworkCoreModule),
    typeof(CoreServiceApplicationContractsModule),
    typeof(CoreServiceApplicationModule)
)]
public class CoreServiceDbMigratorModule : AbpModule
{
    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        context.Services.AddAbpDbContext<CoreServiceHttpApiHostMigrationsDbContext>();
    }
}