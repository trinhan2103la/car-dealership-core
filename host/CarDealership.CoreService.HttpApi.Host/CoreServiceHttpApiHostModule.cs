using System;
using System.Linq;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.OpenApi;
using Serilog;
using CarDealership.CoreService.EntityFrameworkCore;
using CarDealership.CoreService.MultiTenancy;
using CarDealership.CoreService.Startup;
using Volo.Abp;
using Volo.Abp.AspNetCore.MultiTenancy;
using Volo.Abp.AspNetCore.Mvc;
using Volo.Abp.AspNetCore.Serilog;
using Volo.Abp.Autofac;
using Volo.Abp.Modularity;
using Volo.Abp.Swashbuckle;

namespace CarDealership.CoreService;

[DependsOn(
    typeof(CoreServiceHttpApiModule),
    typeof(AbpAutofacModule),
    typeof(AbpAspNetCoreMultiTenancyModule),
    typeof(CoreServiceApplicationModule),
    typeof(CoreServiceEntityFrameworkCoreModule),
    typeof(AbpAspNetCoreSerilogModule),
    typeof(AbpSwashbuckleModule)
)]
public class CoreServiceHttpApiHostModule : AbpModule
{
    // Đã cắt Account + OpenIddict + LeptonX + AuthServer OAuth; xác thực bằng Service_Credential (xem AddServiceCredential()).

    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        var configuration = context.Services.GetConfiguration();

        // /health/live không check dependency; /health/ready check DB.
        context.Services.AddHealthChecks()
            .AddCheck<CarDealership.CoreService.HealthChecks.DatabaseHealthCheck>(
                "postgresql", tags: new[] { "ready" });

        // KHÔNG bật auto/conventional API controller: controller viết tường minh dưới prefix riêng,
        // và ẩn controller do module ABP đăng ký để /api/identity/*, /api/abp/*... trả 404.
        Configure<MvcOptions>(options =>
        {
            options.Conventions.Add(new HideAbpModuleControllersConvention());
            // Mọi action dưới /api/jobs dùng policy ServiceJobs (scope=jobs).
            options.Conventions.Add(new CarDealership.CoreService.Auth.JobsRouteAuthorizationConvention());
        });

        // JWT ES256 của BFF + policy ServiceBff (mặc định) / ServiceJobs.
        CarDealership.CoreService.Auth.ServiceCredentialSetup.AddServiceCredential(context.Services);

        // Edge key chỉ từ biến môi trường EDGE_KEY (đọc lười để cấu hình thêm sau, ví dụ trong test, vẫn có hiệu lực).
        Configure<CarDealership.CoreService.Middleware.EdgeKeyOptions>(options =>
        {
            options.Key = configuration[CarDealership.CoreService.Middleware.EdgeKeyOptions.VariableName];
        });

        // Passphrase mã hóa của ABP chỉ từ biến môi trường STRING_ENCRYPTION_PASSPHRASE.
        var passphrase = configuration[CarDealership.CoreService.Startup.StringEncryptionOptions.VariableName];
        if (!string.IsNullOrWhiteSpace(passphrase))
        {
            Configure<Volo.Abp.Security.Encryption.AbpStringEncryptionOptions>(options =>
            {
                options.DefaultPassPhrase = passphrase;
            });
        }

        ConfigureCors(context, configuration);
        ConfigureSwaggerServices(context, configuration);
    }

    private static void ConfigureSwaggerServices(ServiceConfigurationContext context, IConfiguration configuration)
    {
        context.Services.AddAbpSwaggerGen(options =>
        {
            options.SwaggerDoc("v1", new OpenApiInfo { Title = "CoreService API", Version = "v1" });
            options.DocInclusionPredicate((docName, description) => true);
            options.CustomSchemaIds(type => type.FullName);
        });
    }

    private void ConfigureCors(ServiceConfigurationContext context, IConfiguration configuration)
    {
        context.Services.AddCors(options =>
        {
            options.AddDefaultPolicy(builder =>
            {
                builder
                    .WithOrigins(configuration["App:CorsOrigins"]?
                        .Split(",", StringSplitOptions.RemoveEmptyEntries)
                        .Select(o => o.RemovePostFix("/"))
                        .ToArray() ?? Array.Empty<string>())
                    .SetIsOriginAllowedToAllowWildcardSubdomains()
                    .AllowAnyHeader()
                    .AllowAnyMethod()
                    .AllowCredentials();
            });
        });
    }

    public override void OnApplicationInitialization(ApplicationInitializationContext context)
    {
        // Thiếu biến môi trường bắt buộc thì dừng NGAY trước khi nhận request; Program.cs log Fatal (chỉ TÊN biến) và thoát mã 1.
        RequiredConfiguration.EnsureValid(context.GetConfiguration());

        var app = context.GetApplicationBuilder();
        var env = context.GetEnvironment();

        if (env.IsDevelopment())
        {
            app.UseDeveloperExceptionPage();
        }

        // Correlation_Id đặt ĐẦU pipeline để mọi dòng log (kể cả /health/live) đều có.
        app.UseMiddleware<CarDealership.CoreService.Middleware.CorrelationIdMiddleware>();
        // Edge key: sai/thiếu -> 404 rỗng; chỉ GET /health/live được miễn.
        app.UseMiddleware<CarDealership.CoreService.Middleware.EdgeKeyMiddleware>();
        // Body không phải multipart tối đa 1 MiB (Req 21.10): vượt -> 413 ProblemDetails.
        app.UseMiddleware<CarDealership.CoreService.Middleware.JsonBodyLimitMiddleware>();
        // Một dòng log JSON cho mỗi request hoàn tất (path đã che query nhạy cảm).
        app.UseSerilogRequestLogging(options =>
        {
            options.EnrichDiagnosticContext = (diagnosticContext, httpContext) =>
            {
                var pathAndQuery = httpContext.Request.Path.Value + httpContext.Request.QueryString.Value;
                diagnosticContext.Set("path", CarDealership.CoreService.Logging.LogRedaction.RedactPathAndQuery(pathAndQuery));
                diagnosticContext.Set("statusCode", httpContext.Response.StatusCode);
                // KHÔNG log Authorization/Cookie/X-Edge-Key (xem LogRedaction.IsSensitiveHeader).
            };
        });

        // /health/live phải ĐỘC LẬP DB nên đặt TRƯỚC UseAbpRequestLocalization(): localization đọc Postgres, đặt sau thì DB sập làm /health/live 500.
        // Không check nào chạy: chỉ xác nhận process còn sống, 200 body rỗng.
        app.UseHealthChecks("/health/live", new Microsoft.AspNetCore.Diagnostics.HealthChecks.HealthCheckOptions
        {
            Predicate = _ => false,
            ResponseWriter = (context, _) => System.Threading.Tasks.Task.CompletedTask
        });

        app.UseAbpRequestLocalization();
        app.UseRouting();
        app.UseCors();
        // Đứng sau Edge key, trước authorization.
        app.UseAuthentication();
        // JWT có sub/sid: tra phiên + gắn user id và Role của ABP. Phiên hỏng -> 401.
        app.UseMiddleware<CarDealership.CoreService.Middleware.AdminPrincipalMiddleware>();

        if (MultiTenancyConsts.IsEnabled)
        {
            app.UseMultiTenancy();
        }
        app.UseUnitOfWork();
        app.UseAuthorization();

        // Swagger chỉ bật ở Development để không phơi bề mặt API; CI xuất OpenAPI bằng CLI lúc build.
        if (env.IsDevelopment())
        {
            app.UseSwagger();
            app.UseAbpSwaggerUI(c =>
            {
                c.SwaggerEndpoint("/swagger/v1/swagger.json", "CoreService API");
            });
        }

        app.UseAuditing();
        app.UseAbpSerilogEnrichers();

        // CHỈ map attribute routing. Không dùng UseConfiguredEndpoints(): ABP thêm route quy ước {controller}/{action}
        // và Razor Pages, controller quên [Route] sẽ lộ ra ở /Ten/Action.
        app.UseEndpoints(endpoints =>
        {
            endpoints.MapControllers();

            // /health/ready check DB (tag "ready"), lỗi -> 503. Là ENDPOINT để chịu fallback policy ServiceBff; nằm sau UoW cho DatabaseHealthCheck.
            endpoints.MapHealthChecks("/health/ready", new Microsoft.AspNetCore.Diagnostics.HealthChecks.HealthCheckOptions
            {
                Predicate = check => check.Tags.Contains("ready")
            });
        });
    }
}
