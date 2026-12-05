using System;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Volo.Abp.DependencyInjection;
using CarDealership.CoreService.Data;

namespace CarDealership.CoreService.EntityFrameworkCore;

/// <summary>
/// Áp EF migrations bằng <see cref="CoreServiceHttpApiHostMigrationsDbContext"/> (nơi chứa migrations).
/// Chỉ được gọi bởi chế độ <c>--migrate</c> của host (xem DbMigratorRunner).
/// </summary>
// Tên lớp không kết thúc bằng "CoreServiceDbSchemaMigrator" nên ABP không tự expose theo quy ước tên: khai báo tường minh.
[ExposeServices(typeof(ICoreServiceDbSchemaMigrator))]
public class CoreServiceHostDbSchemaMigrator : ICoreServiceDbSchemaMigrator, ITransientDependency
{
    private readonly IServiceProvider _serviceProvider;

    public CoreServiceHostDbSchemaMigrator(IServiceProvider serviceProvider)
    {
        _serviceProvider = serviceProvider;
    }

    public async Task MigrateAsync()
    {
        /* Resolve từ IServiceProvider (thay vì inject trực tiếp) để lấy đúng
         * connection string của scope hiện tại. */
        await _serviceProvider
            .GetRequiredService<CoreServiceHttpApiHostMigrationsDbContext>()
            .Database
            .MigrateAsync();
    }
}