using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Volo.Abp.Data;
using Volo.Abp.DependencyInjection;

namespace CarDealership.CoreService.Data;

/// <summary>
/// Áp schema (mọi <see cref="ICoreServiceDbSchemaMigrator"/>) rồi chạy data seed.
/// Được gọi bởi chế độ <c>--migrate</c> của host (<c>DbMigratorRunner</c>).
/// </summary>
public class CoreServiceDbMigrationService : ITransientDependency
{
    public ILogger<CoreServiceDbMigrationService> Logger { get; set; }

    private readonly IDataSeeder _dataSeeder;
    private readonly IEnumerable<ICoreServiceDbSchemaMigrator> _dbSchemaMigrators;

    public CoreServiceDbMigrationService(
        IDataSeeder dataSeeder,
        IEnumerable<ICoreServiceDbSchemaMigrator> dbSchemaMigrators)
    {
        _dataSeeder = dataSeeder;
        _dbSchemaMigrators = dbSchemaMigrators;

        Logger = NullLogger<CoreServiceDbMigrationService>.Instance;
    }

    public async Task MigrateAsync()
    {
        Logger.LogInformation("Started database migrations...");

        await MigrateDatabaseSchemaAsync();
        await SeedDataAsync();

        Logger.LogInformation("Successfully completed host database migrations.");
        Logger.LogInformation("You can safely end this process...");
    }

    private async Task MigrateDatabaseSchemaAsync()
    {
        Logger.LogInformation("Migrating schema for host database...");

        foreach (var migrator in _dbSchemaMigrators)
        {
            await migrator.MigrateAsync();
        }
    }

    private async Task SeedDataAsync()
    {
        Logger.LogInformation("Executing host database seed...");

        // KHÔNG truyền email/mật khẩu mặc định của ABP. SuperAdmin lấy từ biến môi trường
        // SEED_SUPERADMIN_EMAIL / SEED_SUPERADMIN_PASSWORD trong RoleSeedContributor.
        await _dataSeeder.SeedAsync(new DataSeedContext());
    }
}