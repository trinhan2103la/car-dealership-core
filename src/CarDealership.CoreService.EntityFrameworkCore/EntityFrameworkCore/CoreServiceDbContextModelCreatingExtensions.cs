using Microsoft.EntityFrameworkCore;
using Volo.Abp;
using Volo.Abp.AuditLogging.EntityFrameworkCore;
using Volo.Abp.BackgroundJobs.EntityFrameworkCore;
using Volo.Abp.EntityFrameworkCore.Modeling;
using Volo.Abp.Identity.EntityFrameworkCore;
using Volo.Abp.PermissionManagement.EntityFrameworkCore;
using Volo.Abp.SettingManagement.EntityFrameworkCore;
using CarDealership.CoreService.EntityFrameworkCore.Analytics;
using CarDealership.CoreService.EntityFrameworkCore.Audit;
using CarDealership.CoreService.EntityFrameworkCore.Catalog;
using CarDealership.CoreService.EntityFrameworkCore.Identity;
using CarDealership.CoreService.EntityFrameworkCore.Leads;
using CarDealership.CoreService.EntityFrameworkCore.Settings;
using CarDealership.CoreService.EntityFrameworkCore.Showrooms;

namespace CarDealership.CoreService.EntityFrameworkCore;

/// <summary>
/// Điểm cấu hình model duy nhất của Core_API: <see cref="CoreServiceDbContext"/> (runtime) và <c>CoreServiceHttpApiHostMigrationsDbContext</c> (migrations) đều gọi hàm này.
/// </summary>
public static class CoreServiceDbContextModelCreatingExtensions
{
    public static void ConfigureCoreService(this ModelBuilder builder)
    {
        Check.NotNull(builder, nameof(builder));

        /* Module của ABP */
        builder.ConfigurePermissionManagement();
        builder.ConfigureSettingManagement();
        builder.ConfigureBackgroundJobs();
        builder.ConfigureAuditLogging();
        builder.ConfigureIdentity();

        /* Module của dự án: mỗi module một file Configure riêng. */
        builder.ConfigureCatalog();
        builder.ConfigureShowrooms();
        builder.ConfigureLeads();
        builder.ConfigureProjectIdentity();
        builder.ConfigureProjectSettings();
        builder.ConfigureProjectAudit();
        builder.ConfigureAnalytics();
    }
}