using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Serilog;
using Serilog.Events;
using Serilog.Formatting.Compact;
using CarDealership.CoreService.DbMigrator;

namespace CarDealership.CoreService;

public class Program
{
    public async static Task<int> Main(string[] args)
    {
        Log.Logger = new LoggerConfiguration()
#if DEBUG
            .MinimumLevel.Debug()
#else
            .MinimumLevel.Information()
#endif
            .MinimumLevel.Override("Microsoft", LogEventLevel.Information)
            // Dòng "Request starting" của framework ghi NGUYÊN query string (không qua LogRedaction) nên token gửi nhầm vào URL sẽ lọt vào log.
            // UseSerilogRequestLogging đã có một dòng mỗi request (query đã che), nên tắt dòng thô này.
            .MinimumLevel.Override("Microsoft.AspNetCore.Hosting.Diagnostics", LogEventLevel.Warning)
            .MinimumLevel.Override("Microsoft.EntityFrameworkCore", LogEventLevel.Warning)
            .Enrich.FromLogContext()
            // Log JSON có cấu trúc (CompactJsonFormatter), service name = core-api.
            .Enrich.WithProperty("service", "core-api")
            // Đọc environment từ ASPNETCORE_ENVIRONMENT vì logger tạo trước WebApplicationBuilder.
            .Enrich.WithProperty(
                "environment",
                Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT") ?? "Production")
            .WriteTo.Async(c => c.Console(new CompactJsonFormatter()))
            .WriteTo.Async(c => c.File(new CompactJsonFormatter(), "Logs/logs.json"))
            .CreateLogger();

        try
        {
            // "--migrate": áp migration + seed rồi thoát, không dựng web host.
            if (DbMigratorRunner.IsRequested(args))
            {
                Log.Information("Starting database migration (--migrate).");
                return await DbMigratorRunner.RunAsync(args);
            }

            Log.Information("Starting CarDealership.CoreService.HttpApi.Host.");
            var builder = WebApplication.CreateBuilder(args);
            builder.Host.AddAppSettingsSecretsJson()
                .UseAutofac()
                .UseSerilog();
            await builder.AddApplicationAsync<CoreServiceHttpApiHostModule>();
            var app = builder.Build();
            await app.InitializeApplicationAsync();
            await app.RunAsync();
            return 0;
        }
        catch (Exception ex)
        {
            if (ex is HostAbortedException)
            {
                throw;
            }

            Log.Fatal(ex, "Host terminated unexpectedly!");
            return 1;
        }
        finally
        {
            Log.CloseAndFlush();
        }
    }
}
