using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using CarDealership.CoreService.Audit;
using CarDealership.CoreService.Catalog;
using CarDealership.CoreService.Contracts.Leads;
using CarDealership.CoreService.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Shouldly;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Identity;
using Volo.Abp.Modularity;
using Volo.Abp.Security.Claims;
using Volo.Abp.Timing;
using Volo.Abp.Tracing;
using Volo.Abp.Uow;
using AbpIdentityUser = Volo.Abp.Identity.IdentityUser;

namespace CarDealership.CoreService;

/// <summary>Công tắc cho test: số lịch lái thử tương lai mà <see cref="IUpcomingTestDriveCounter"/> sẽ báo (mặc định 0 như bản MVP).</summary>
public class UpcomingTestDriveSwitch
{
    public int Count { get; set; }
}

public sealed class SwitchableUpcomingTestDriveCounter : IUpcomingTestDriveCounter
{
    private readonly UpcomingTestDriveSwitch _switch;

    public SwitchableUpcomingTestDriveCounter(UpcomingTestDriveSwitch @switch) => _switch = @switch;

    public Task<int> CountAsync(Guid showroomId, DateTime nowUtc) => Task.FromResult(_switch.Count);
}

/// <summary>
/// Module test cho P3 (Showrooms, Settings): giữ UoW có transaction và công tắc "ghi audit lỗi" của <see cref="CoreServiceCatalogTestModule"/>,
/// thêm công tắc số lịch lái thử tương lai (hợp đồng của Leads, chưa có ở P3).
/// </summary>
[DependsOn(typeof(CoreServiceCatalogTestModule))]
public class CoreServiceAdminTestModule : AbpModule
{
    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        context.Services.AddSingleton<FakeClock>();
        context.Services.Replace(ServiceDescriptor.Singleton<IClock>(sp => sp.GetRequiredService<FakeClock>()));
        context.Services.AddSingleton<UpcomingTestDriveSwitch>();
        context.Services.Replace(ServiceDescriptor.Transient<IUpcomingTestDriveCounter>(
            sp => new SwitchableUpcomingTestDriveCounter(sp.GetRequiredService<UpcomingTestDriveSwitch>())));
    }
}

/// <summary>Nền chung cho test P3: UoW thật có transaction, đóng vai Admin_User, truy vấn DB, dựng user theo Role.</summary>
public abstract class AdminTestBase : CoreServiceTestBase<CoreServiceAdminTestModule>
{
    public const string GoodPassword = "Aa1!Zq8#wLpX2mNv";

    protected static readonly Guid ActorId = Guid.Parse("11111111-2222-3333-4444-555555555555");

    protected AuditFaultSwitch FaultSwitch => GetRequiredService<AuditFaultSwitch>();

    protected UpcomingTestDriveSwitch UpcomingTestDrives => GetRequiredService<UpcomingTestDriveSwitch>();

    protected Task<T> WithDbAsync<T>(Func<CoreServiceDbContext, Task<T>> action) =>
        WithUnitOfWorkAsync(async () =>
        {
            var db = await GetRequiredService<IDbContextProvider<CoreServiceDbContext>>().GetDbContextAsync();
            return await action(db);
        });

    /// <summary>Chạy <paramref name="action"/> như một request của Admin_User <see cref="ActorId"/> với Correlation_Id đã cho.</summary>
    protected async Task<T> AsAdminAsync<T>(Func<Task<T>> action, string correlationId = "test-cid")
    {
        var accessor = GetRequiredService<ICurrentPrincipalAccessor>();
        var principal = new ClaimsPrincipal(new ClaimsIdentity(
            new[] { new Claim(AbpClaimTypes.UserId, ActorId.ToString()), new Claim(AbpClaimTypes.UserName, "admin") },
            "test"));
        using (accessor.Change(principal))
        using (GetRequiredService<ICorrelationIdProvider>().Change(correlationId))
        {
            // new AbpUnitOfWorkOptions() mặc định KHÔNG transaction; request không phải GET thì có, nên bật tường minh.
            return await WithUnitOfWorkAsync(new AbpUnitOfWorkOptions { IsTransactional = true }, action);
        }
    }

    protected Task AsAdminAsync(Func<Task> action, string correlationId = "test-cid") =>
        AsAdminAsync(async () =>
        {
            await action();
            return 0;
        }, correlationId);

    protected Task<List<AuditEntry>> AuditEntriesAsync(string? entityId = null, string? entityType = null) =>
        WithDbAsync(db => db.AuditEntries.AsNoTracking()
            .Where(e => (entityId == null || e.EntityId == entityId) && (entityType == null || e.EntityType == entityType))
            .OrderBy(e => e.OccurredAt)
            .ToListAsync());

    /// <summary>Tạo Admin_User thật (ABP Identity) với các Role đã seed.</summary>
    protected async Task<Guid> CreateUserAsync(params string[] roles)
    {
        var email = $"user{Guid.NewGuid():N}"[..20] + "@example.com";
        return await WithUnitOfWorkAsync(async () =>
        {
            var userManager = GetRequiredService<IdentityUserManager>();
            var user = new AbpIdentityUser(Guid.NewGuid(), email, email);
            (await userManager.CreateAsync(user, GoodPassword)).Succeeded.ShouldBeTrue();
            foreach (var role in roles)
            {
                (await userManager.AddToRoleAsync(user, role)).Succeeded.ShouldBeTrue();
            }

            return user.Id;
        });
    }
}