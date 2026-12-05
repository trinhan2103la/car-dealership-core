using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Serilog;
using Volo.Abp;
using Volo.Abp.Data;
using CarDealership.CoreService.Data;

namespace CarDealership.CoreService.DbMigrator;

/// <summary>
/// Chế độ <c>dotnet CarDealership.CoreService.HttpApi.Host.dll --migrate</c>: áp EF migrations + data seed rồi thoát.
/// Thay cho project DbMigrator cũ: cùng một image với Core_API, chỉ khác tham số dòng lệnh.
/// Mã thoát 0 khi xong, khác 0 khi lỗi (CI/compose/Render dựa vào mã này).
/// </summary>
public static class DbMigratorRunner
{
    public const string Argument = "--migrate";

    public static bool IsRequested(string[] args) => args.Contains(Argument, StringComparer.Ordinal);

    public static async Task<int> RunAsync(string[] args)
    {
        var hostArgs = args.Where(a => !string.Equals(a, Argument, StringComparison.Ordinal)).ToArray();

        await Host.CreateDefaultBuilder(hostArgs)
            .AddAppSettingsSecretsJson()
            .ConfigureLogging((_, logging) => logging.ClearProviders())
            .ConfigureServices(services => services.AddHostedService<DbMigratorHostedService>())
            .RunConsoleAsync();

        return Environment.ExitCode;
    }

    private sealed class DbMigratorHostedService : IHostedService
    {
        private readonly IHostApplicationLifetime _lifetime;
        private readonly IConfiguration _configuration;

        public DbMigratorHostedService(IHostApplicationLifetime lifetime, IConfiguration configuration)
        {
            _lifetime = lifetime;
            _configuration = configuration;
        }

        public async Task StartAsync(CancellationToken cancellationToken)
        {
            try
            {
                using var application = await AbpApplicationFactory.CreateAsync<CoreServiceDbMigratorModule>(options =>
                {
                    options.Services.ReplaceConfiguration(_configuration);
                    options.UseAutofac();
                    options.Services.AddLogging(c => c.AddSerilog());
                    options.AddDataMigrationEnvironment();
                });

                await application.InitializeAsync();

                await application
                    .ServiceProvider
                    .GetRequiredService<CoreServiceDbMigrationService>()
                    .MigrateAsync();

                await application.ShutdownAsync();
            }
            catch (Exception ex)
            {
                Log.Fatal(ex, "Database migration failed.");
                Environment.ExitCode = 1;
            }
            finally
            {
                _lifetime.StopApplication();
            }
        }

        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }
}