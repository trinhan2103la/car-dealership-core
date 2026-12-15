using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CarDealership.CoreService.Seed;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Volo.Abp.Data;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Guids;
using Volo.Abp.Uow;

namespace CarDealership.CoreService.Showrooms.Seed;

/// <summary>
/// Seed Demo_Data Showroom (Req 25.1–25.3, 25.9) từ <c>seed/demo/showrooms.json</c>.
/// - Chỉ chạy khi <c>SEED_ENVIRONMENT</c> là <c>dev</c> hoặc <c>demo</c>; <c>prod</c> hoặc không đặt thì KHÔNG tạo Showroom nào;
///   giá trị lạ thì lỗi. <c>dev</c> tạo thêm 5 Showroom giả (tất định); <c>demo</c> chỉ tạo các Showroom trong file.
/// - Kiểm TOÀN BỘ dữ liệu (qua chính aggregate Showroom) trước khi ghi gì.
/// - Idempotent theo tên (không phân biệt hoa thường): đã có thì giữ nguyên (không đè lên chỉnh sửa của admin), chạy lại không tăng bản ghi.
/// - Mọi bản ghi có <c>isDemo = true</c>. Một unit of work: lỗi giữa chừng thì rollback toàn bộ.
/// </summary>
public class ShowroomSeedContributor : IDataSeedContributor, ITransientDependency
{
    private readonly IRepository<Showroom, Guid> _showrooms;
    private readonly IGuidGenerator _guids;
    private readonly IOptions<ShowroomSeedOptions> _options;

    public ILogger<ShowroomSeedContributor> Logger { get; set; } = NullLogger<ShowroomSeedContributor>.Instance;

    public ShowroomSeedContributor(
        IRepository<Showroom, Guid> showrooms,
        IGuidGenerator guids,
        IOptions<ShowroomSeedOptions> options)
    {
        _showrooms = showrooms;
        _guids = guids;
        _options = options;
    }

    public virtual Task SeedAsync(DataSeedContext context) => SeedAsync(_options.Value);

    [UnitOfWork(isTransactional: true)]
    public virtual async Task SeedAsync(ShowroomSeedOptions options)
    {
        var environment = SeedEnvironment.ResolveSeeding(options.Environment);
        if (environment is null)
        {
            Logger.LogInformation("{Variable} chưa đặt hoặc là prod: không seed Showroom.", SeedEnvironment.Variable);
            return;
        }

        // Kiểm hết trước khi ghi.
        var inputs = ShowroomSeedLoader.Load(options.DataPath).ToList();
        if (environment == SeedEnvironment.Dev)
        {
            inputs.AddRange(ShowroomSeedLoader.DevFakes());
        }

        var created = 0;
        foreach (var input in inputs)
        {
            var lower = input.Name!.Trim().ToLowerInvariant();
            if (await _showrooms.AnyAsync(s => s.Name.ToLower() == lower))
            {
                continue;
            }

            await _showrooms.InsertAsync(new Showroom(_guids.Create(), input, isDemo: true), autoSave: true);
            created++;
        }

        Logger.LogInformation("Seed Showroom ({Environment}): tạo {Created}/{Total}.", environment, created, inputs.Count);
    }
}