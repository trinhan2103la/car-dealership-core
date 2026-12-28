using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CarDealership.CoreService.Catalog;
using CarDealership.CoreService.Catalog.CarModels;
using CarDealership.CoreService.Seed;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Volo.Abp.Data;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Timing;
using Volo.Abp.Uow;

namespace CarDealership.CoreService.Analytics.Seed;

/// <summary>
/// Seed event analytics giả (Ngày 236; Req 25.1-25.3, 25.13) từ <c>seed/demo/analytics.json</c>.
/// - Chỉ chạy khi <c>SEED_ENVIRONMENT</c> là <c>dev</c> hoặc <c>demo</c>; <c>prod</c> hoặc không đặt thì KHÔNG tạo event nào và
///   không chạy aggregate; giá trị lạ thì lỗi to.
/// - <c>demo</c>: lô <c>demo</c> (60 ngày lịch giờ VN kết thúc hôm qua). <c>dev</c>: lô <c>demo</c> cộng lô giả <c>dev</c>.
/// - Mọi event có <c>is_demo = true</c>. Event sinh tất định; idempotent theo khóa tự nhiên (visitor, type, path, client_at):
///   chỉ ghi event chưa có, nên chạy lại không tăng số dòng.
/// - Ghi event trong MỘT unit of work riêng (commit xong mới tính), rồi chạy <see cref="AnalyticsAggregationService"/> để dashboard
///   có số ngay (không chờ cron). Aggregate bị bỏ qua (khóa advisory đang do lần chạy khác giữ) thì chỉ ghi log; lần cron sau tính bù.
/// - Nếu catalog chưa seed thì chỉ có <c>page_view</c>; chạy lại sau khi có catalog sẽ bổ sung <c>car_detail_view</c>.
/// </summary>
public class AnalyticsDemoSeedContributor : IDataSeedContributor, ITransientDependency
{
    private readonly IRepository<AnalyticsEvent, long> _events;
    private readonly IRepository<CarModel, Guid> _carModels;
    private readonly AnalyticsAggregationService _aggregation;
    private readonly IUnitOfWorkManager _unitOfWorkManager;
    private readonly IClock _clock;
    private readonly IOptions<AnalyticsSeedOptions> _options;

    public ILogger<AnalyticsDemoSeedContributor> Logger { get; set; } = NullLogger<AnalyticsDemoSeedContributor>.Instance;

    public AnalyticsDemoSeedContributor(
        IRepository<AnalyticsEvent, long> events,
        IRepository<CarModel, Guid> carModels,
        AnalyticsAggregationService aggregation,
        IUnitOfWorkManager unitOfWorkManager,
        IClock clock,
        IOptions<AnalyticsSeedOptions> options)
    {
        _events = events;
        _carModels = carModels;
        _aggregation = aggregation;
        _unitOfWorkManager = unitOfWorkManager;
        _clock = clock;
        _options = options;
    }

    public virtual Task SeedAsync(DataSeedContext context) => SeedAsync(_options.Value);

    public virtual async Task SeedAsync(AnalyticsSeedOptions options)
    {
        var environment = SeedEnvironment.ResolveSeeding(options.Environment);
        if (environment is null)
        {
            Logger.LogInformation("{Variable} chưa đặt hoặc là prod: không seed event analytics.", SeedEnvironment.Variable);
            return;
        }

        // Kiểm hết trước khi ghi.
        var seed = AnalyticsSeedLoader.Load(options.DataPath);
        var batches = new List<SeedEventBatch> { seed.Demo };
        if (environment == SeedEnvironment.Dev)
        {
            batches.Add(seed.Dev);
        }

        var today = AnalyticsTime.DayOf(_clock.Now);
        int created, total;
        using (var uow = _unitOfWorkManager.Begin(requiresNew: true, isTransactional: true))
        {
            var models = (await _carModels.GetListAsync(m => m.Status == CatalogStatus.Published))
                .OrderBy(m => m.Slug, StringComparer.Ordinal)
                .Take(seed.MaxCarModels)
                .Select(m => (m.Id, m.Slug))
                .ToList();

            var generated = batches.SelectMany(b => AnalyticsSeedLoader.Generate(b, today, models)).ToList();
            total = generated.Count;

            var from = AnalyticsTime.StartOfDayUtc(today.AddDays(-batches.Max(b => b.Days)));
            var to = AnalyticsTime.StartOfDayUtc(today);
            var existing = (await _events.GetListAsync(e => e.IsDemo && e.ClientAt >= from && e.ClientAt < to))
                .Select(e => Key(e.VisitorId, e.Type, e.Path, e.ClientAt))
                .ToHashSet();

            var now = DateTime.SpecifyKind(_clock.Now.ToUniversalTime(), DateTimeKind.Utc);
            var fresh = generated
                .Where(g => existing.Add(Key(g.VisitorId, g.Type, g.Path, g.ClientAtUtc)))
                .Select(g => new AnalyticsEvent
                {
                    Type = g.Type,
                    VisitorId = g.VisitorId,
                    Path = g.Path,
                    CarModelId = g.CarModelId,
                    ReferrerDomain = g.ReferrerDomain,
                    Device = g.Device,
                    ClientAt = g.ClientAtUtc,
                    ReceivedAt = now,
                    IsDemo = true,
                })
                .ToList();

            if (fresh.Count > 0)
            {
                await _events.InsertManyAsync(fresh, autoSave: true);
            }

            created = fresh.Count;
            await uow.CompleteAsync();
        }

        Logger.LogInformation("Seed analytics ({Environment}): tạo {Created}/{Total} event.", environment, created, total);

        // Event đã commit; tính aggregate để dashboard có số ngay.
        var result = await _aggregation.RunAsync();
        if (result.Skipped)
        {
            Logger.LogWarning("Seed analytics: aggregate bị bỏ qua vì lần chạy khác đang giữ khóa; cron sau sẽ tính bù.");
        }
    }

    private static (Guid, string, string, long) Key(Guid visitor, string type, string path, DateTime clientAt) =>
        (visitor, type, path, clientAt.Ticks);
}
