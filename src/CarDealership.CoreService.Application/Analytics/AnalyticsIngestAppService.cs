using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Options;

namespace CarDealership.CoreService.Analytics;

/// <summary>
/// Nhận batch Analytics_Event đã lọc từ BFF (Req 18.6, 18.7, 18.11). Chỉ BFF gọi (fallback policy ServiceBff: JWT scope=bff).
/// Core tự loại <c>unknown_car_model</c> (CarModel không tồn tại) và <c>clock_skew</c> (<c>client_at</c> lệch quá 24 giờ so với
/// giờ server), cộng số đếm <c>dropped</c> do BFF gửi, rồi ghi event và drop counter trong cùng một transaction.
/// Ngày của drop counter là ngày nhận theo Asia/Ho_Chi_Minh (không dùng giờ máy).
/// </summary>
public class AnalyticsIngestAppService : CoreServiceAppService, IAnalyticsIngestAppService
{
    /// <summary>Độ lệch tối đa cho phép giữa <c>client_at</c> và giờ server (Req 18.7).</summary>
    public static readonly TimeSpan MaxClockSkew = TimeSpan.FromHours(24);

    /// <summary>Chặn số đếm <c>dropped</c> bất thường (một lần gửi không thể hợp lý hơn thế này).</summary>
    private const long MaxDroppedPerReason = 1_000_000;

    private static readonly HashSet<string> Types = new(StringComparer.Ordinal) { AnalyticsEvent.PageView, AnalyticsEvent.CarDetailView };
    private static readonly HashSet<string> Devices = new(StringComparer.Ordinal) { "mobile", "tablet", "desktop" };

    private readonly IAnalyticsIngestStore _store;
    private readonly IOptions<AnalyticsOptions> _options;

    public AnalyticsIngestAppService(IAnalyticsIngestStore store, IOptions<AnalyticsOptions> options)
    {
        _store = store;
        _options = options;
    }

    public virtual async Task<IngestAnalyticsResultDto> IngestAsync(IngestAnalyticsInput input)
    {
        var now = DateTime.SpecifyKind(Clock.Now.ToUniversalTime(), DateTimeKind.Utc);
        var drops = new Dictionary<string, long>(StringComparer.Ordinal);

        foreach (var (reason, count) in input.Dropped ?? new Dictionary<string, long>())
        {
            if (AnalyticsDropReasons.FromBff.Contains(reason) && count > 0)
            {
                Add(drops, reason, Math.Min(count, MaxDroppedPerReason));
            }
        }

        // 1) Kiểm định dạng từng event.
        var candidates = new List<AnalyticsEventRow>();
        foreach (var e in input.Events ?? new List<IngestEventInput>())
        {
            if (TryRead(e) is { } row)
            {
                candidates.Add(row);
            }
            else
            {
                Add(drops, AnalyticsDropReasons.InvalidSchema, 1);
            }
        }

        // 2) Lệch giờ quá 24 giờ so với giờ server (cả hai phía).
        var accepted = new List<AnalyticsEventRow>();
        foreach (var row in candidates)
        {
            if ((row.ClientAtUtc - now).Duration() > MaxClockSkew)
            {
                Add(drops, AnalyticsDropReasons.ClockSkew, 1);
            }
            else
            {
                accepted.Add(row);
            }
        }

        // 3) CarModel không tồn tại.
        var modelIds = accepted.Where(r => r.CarModelId.HasValue).Select(r => r.CarModelId!.Value).Distinct().ToList();
        if (modelIds.Count > 0)
        {
            var existing = await _store.FindExistingCarModelsAsync(modelIds);
            var kept = new List<AnalyticsEventRow>();
            foreach (var row in accepted)
            {
                if (row.CarModelId is { } id && !existing.Contains(id))
                {
                    Add(drops, AnalyticsDropReasons.UnknownCarModel, 1);
                }
                else
                {
                    kept.Add(row);
                }
            }

            accepted = kept;
        }

        if (accepted.Count > 0 || drops.Count > 0)
        {
            await _store.SaveAsync(accepted, drops, AnalyticsTime.DayOf(now), now, _options.Value.EventsAreDemo);
        }

        return new IngestAnalyticsResultDto
        {
            Accepted = accepted.Count,
            Rejected = (input.Events?.Count ?? 0) - accepted.Count,
        };
    }

    private static AnalyticsEventRow? TryRead(IngestEventInput e)
    {
        if (e.Type is null || !Types.Contains(e.Type)
            || e.VisitorId == Guid.Empty
            || e.Path is null || e.Path.Length == 0 || e.Path.Length > AnalyticsEvent.MaxPathLength || e.Path[0] != '/'
            || e.Path.Any(char.IsControl)
            || (e.ReferrerDomain ?? string.Empty).Length > AnalyticsEvent.MaxReferrerDomainLength
            || e.Device is null || !Devices.Contains(e.Device)
            || (e.Type == AnalyticsEvent.CarDetailView && e.CarModelId is null)
            || e.CarModelId == Guid.Empty)
        {
            return null;
        }

        return new AnalyticsEventRow(
            e.Type, e.VisitorId, e.Path, e.CarModelId, e.ReferrerDomain ?? string.Empty, e.Device, e.ClientAt.UtcDateTime);
    }

    private static void Add(Dictionary<string, long> drops, string reason, long count) =>
        drops[reason] = drops.GetValueOrDefault(reason) + count;
}
