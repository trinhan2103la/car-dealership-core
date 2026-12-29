using Microsoft.EntityFrameworkCore;
using Volo.Abp.Data;
using Volo.Abp.EntityFrameworkCore;

namespace CarDealership.CoreService.EntityFrameworkCore;

/// <summary>DbContext chỉ dùng cho EF migrations; runtime dùng <see cref="CoreServiceDbContext"/>, cả hai cùng gọi <c>ConfigureCoreService()</c>.</summary>
[ConnectionStringName("Default")]
public class CoreServiceHttpApiHostMigrationsDbContext : AbpDbContext<CoreServiceHttpApiHostMigrationsDbContext>
{
    public CoreServiceHttpApiHostMigrationsDbContext(
        DbContextOptions<CoreServiceHttpApiHostMigrationsDbContext> options)
        : base(options)
    {
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.ConfigureCoreService();
    }
}