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
/// Seed Demo_Data Showroom (Req 25.1–25.3, 25.9) từ <c>seed/demo/showrooms.json</c>, chỉ khi <c>SEED_ENVIRONMENT</c> là <c>dev</c> (thêm 5 Showroom giả tất định) hoặc <c>demo</c>; giá trị lạ thì lỗi.
/// Kiểm toàn bộ dữ liệu trước khi ghi; idempotent theo tên (đã có thì giữ nguyên, không đè chỉnh sửa của admin); một unit of work nên lỗi thì rollback toàn bộ.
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