using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Volo.Abp.Data;
using Volo.Abp.Identity;
using Volo.Abp.Modularity;
using Volo.Abp.PermissionManagement;
using Volo.Abp.PermissionManagement.Identity;
using AbpIdentityUser = Volo.Abp.Identity.IdentityUser;

namespace CarDealership.CoreService.Identity;

/// <summary>
/// Module Identity của dự án (mở rộng ABP Identity): mật khẩu 12–128, seed 9 Permission, 4 Role và SuperAdmin đầu tiên.
/// DependsOn ABP Identity/PermissionManagement để cấu hình của ta được nạp SAU và ghi đè được mặc định.
/// </summary>
[DependsOn(
    typeof(AbpIdentityDomainModule),
    typeof(AbpPermissionManagementDomainIdentityModule))]
public class IdentityDomainModule : AbpModule
{
    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        // Đường thường (UserManager): IdentityOptions lấy từ đây; độ phức tạp mật khẩu GIỮ mặc định của ABP.
        Configure<IdentityOptions>(options =>
        {
            options.Password.RequiredLength = PasswordPolicy.MinLength;

            // LoginAttemptPolicy là nguồn sự thật duy nhất cho khóa đăng nhập.
            options.Lockout.AllowedForNewUsers = false;
        });

        // Giữ cả hai biên 12–128 bất kể cấu hình/setting (ASP.NET Identity không có độ dài tối đa).
        context.Services.AddTransient<IPasswordValidator<AbpIdentityUser>, PasswordLengthValidator>();

        // email/mật khẩu SuperAdmin chỉ lấy từ biến môi trường, không có mặc định trong mã nguồn.
        var configuration = context.Services.GetConfiguration();
        Configure<SuperAdminSeedOptions>(options =>
        {
            options.Email = configuration[SuperAdminSeedOptions.EmailVariable];
            options.Password = configuration[SuperAdminSeedOptions.PasswordVariable];
        });

        // Gỡ seed mặc định của ABP (role admin, admin@abp.io) vì trái quy tắc dự án; RoleSeedContributor thay thế.
        Configure<AbpDataSeedOptions>(options =>
        {
            options.Contributors.Remove(typeof(IdentityDataSeedContributor));
            options.Contributors.Remove(typeof(PermissionDataSeedContributor));
        });
    }
}
