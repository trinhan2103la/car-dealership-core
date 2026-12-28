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
    }
}
