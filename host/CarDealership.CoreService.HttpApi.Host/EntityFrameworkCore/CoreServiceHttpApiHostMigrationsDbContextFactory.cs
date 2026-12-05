using System;
using System.IO;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.Configuration;

namespace CarDealership.CoreService.EntityFrameworkCore;

/* Dùng cho lệnh EF Core (dotnet ef migrations add / script). Chạy với -p và -s cùng trỏ vào host/.
 * Chuỗi kết nối lấy từ appsettings.json của host; biến môi trường ConnectionStrings__Default ghi đè. */
public class CoreServiceHttpApiHostMigrationsDbContextFactory
    : IDesignTimeDbContextFactory<CoreServiceHttpApiHostMigrationsDbContext>
{
    public CoreServiceHttpApiHostMigrationsDbContext CreateDbContext(string[] args)
    {
        // https://www.npgsql.org/efcore/release-notes/6.0.html#opting-out-of-the-new-timestamp-mapping-logic
        AppContext.SetSwitch("Npgsql.EnableLegacyTimestampBehavior", true);
        CoreServiceEfCoreEntityExtensionMappings.Configure();

        var configuration = BuildConfiguration();

        var builder = new DbContextOptionsBuilder<CoreServiceHttpApiHostMigrationsDbContext>()
            .UseNpgsql(configuration.GetConnectionString("Default"));

        return new CoreServiceHttpApiHostMigrationsDbContext(builder.Options);
    }

    private static IConfigurationRoot BuildConfiguration()
    {
        return new ConfigurationBuilder()
            .SetBasePath(Directory.GetCurrentDirectory())
            .AddJsonFile("appsettings.json", optional: false)
            .AddEnvironmentVariables()
            .Build();
    }
}