using Microsoft.EntityFrameworkCore;
using Volo.Abp.Data;
using Volo.Abp.EntityFrameworkCore;

namespace CarDealership.CoreService.EntityFrameworkCore;

/// <summary>
/// DbContext chỉ phục vụ EF migrations (tạo/áp migration). Runtime dùng <see cref="CoreServiceDbContext"/>.
/// Cả hai cùng gọi <c>ConfigureCoreService()</c> nên model giống hệt nhau; đổi model ở một nơi (extension của module).
/// </summary>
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