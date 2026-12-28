using System;
using Microsoft.Extensions.DependencyInjection;
using Volo.Abp.Modularity;

namespace CarDealership.CoreService.Analytics;

/// <summary>
/// Module Analytics (event + aggregate + dashboard). Bảng dùng tiền tố "ana_".
/// Event nhận ở Environment <c>dev</c>/<c>demo</c> (biến <c>SEED_ENVIRONMENT</c>) được gắn <c>is_demo</c>.
/// </summary>
public class AnalyticsDomainModule : AbpModule
{
    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        var environment = context.Services.GetConfiguration()["SEED_ENVIRONMENT"]?.Trim();
        Configure<AnalyticsOptions>(options =>
        {
            options.EventsAreDemo =
                string.Equals(environment, "dev", StringComparison.OrdinalIgnoreCase)
                || string.Equals(environment, "demo", StringComparison.OrdinalIgnoreCase);
        });

        // Seed event giả (Ngày 236): môi trường và thư mục dữ liệu lấy từ cùng biến môi trường với seed Showroom/Catalog.
        var configuration = context.Services.GetConfiguration();
        Configure<Seed.AnalyticsSeedOptions>(options =>
        {
            options.Environment = configuration[CarDealership.CoreService.Seed.SeedEnvironment.Variable];
            var path = configuration[CarDealership.CoreService.Seed.SeedEnvironment.DataPathVariable];
            if (!string.IsNullOrWhiteSpace(path))
            {
                options.DataPath = path;
            }
        });
    }
}
