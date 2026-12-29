using CarDealership.CoreService.Identity;
using Volo.Abp.Modularity;

namespace CarDealership.CoreService;

[DependsOn(
    typeof(CoreServiceDomainModule),
    typeof(CoreServiceTestBaseModule)
)]
public class CoreServiceDomainTestModule : AbpModule
{
    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        // Ngoài test, SuperAdmin lấy từ SEED_SUPERADMIN_*; test cấp tài khoản cố định để mọi test có đúng một SuperAdmin đã biết.
        Configure<SuperAdminSeedOptions>(options =>
        {
            options.Email = CoreServiceTestConsts.SuperAdminEmail;
            options.Password = CoreServiceTestConsts.SuperAdminPassword;
        });
    }
}
