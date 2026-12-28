using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace CarDealership.CoreService.Analytics.Seed;

/// <summary>Cấu hình seed event analytics. Chỉ <c>dev</c> và <c>demo</c> tạo dữ liệu; <c>prod</c> hoặc thiếu biến thì bỏ qua.</summary>
public class AnalyticsSeedOptions
{
    public string? Environment { get; set; }

    /// <summary>Thư mục chứa <c>analytics.json</c>. Mặc định: <c>seed/demo</c> cạnh file chạy (host copy vào output).</summary>
    public string DataPath { get; set; } = Path.Combine(AppContext.BaseDirectory, "seed", "demo");
}

// ---------------------------------------------------------------- analytics.json

public sealed class SeedRange
{
    public int Min { get; set; }

    public int Max { get; set; }
}

/// <summary>Một lô event giả. <see cref="BatchKey"/> là khóa tự nhiên của lô: cùng khóa + cùng ngày + cùng thứ tự khách thì cùng event.</summary>
public sealed class SeedEventBatch
{
    public string BatchKey { get; set; } = string.Empty;

    /// <summary>Số ngày lịch (giờ VN) kết thúc ở hôm qua.</summary>
    public int Days { get; set; }

    public SeedRange VisitorsPerDay { get; set; } = new();

    public SeedRange PagesPerVisit { get; set; } = new();

    /// <summary>Xác suất (0..1) một lượt khách xem chi tiết một mẫu xe. Bỏ qua nếu chưa có CarModel Published.</summary>
    public double CarDetailRatio { get; set; }

    public Dictionary<string, int> Devices { get; set; } = new();

    public List<string> ReferrerDomains { get; set; } = new();

    public List<string> Paths { get; set; } = new();
}

public sealed class SeedAnalytics
{
    /// <summary>Lô cho cả <c>demo</c> và <c>dev</c>.</summary>
    public SeedEventBatch Demo { get; set; } = new();

    /// <summary>Lô giả thêm chỉ cho <c>dev</c> (ngắn hơn, lượng khách lớn hơn).</summary>
    public SeedEventBatch Dev { get; set; } = new();

    public int MaxCarModels { get; set; } = 5;
}

/// <summary>Một event giả đã sinh. Khóa tự nhiên: (VisitorId, Type, Path, ClientAt).</summary>
public sealed record GeneratedEvent(
    string Type, Guid VisitorId, string Path, Guid? CarModelId, string ReferrerDomain, string Device, DateTime ClientAtUtc);

/// <summary>Đọc và kiểm <c>analytics.json</c> TRƯỚC khi ghi gì, rồi sinh event tất định (không dùng đồng hồ hay random toàn cục).</summary>
public static class AnalyticsSeedLoader
{
    public const string FileName = "analytics.json";

    /// <summary>Số ngày tối đa của một lô: raw giữ 90 ngày (retention), lô dài hơn sẽ bị xóa rồi seed lại.</summary>
    public const int MaxDays = 85;

    private static readonly string[] AllowedDevices = { "desktop", "mobile", "tablet" };

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    public static SeedAnalytics Load(string dataPath)
    {
        var file = Path.Combine(dataPath, FileName);
        if (!File.Exists(file))
        {
            throw new InvalidOperationException($"Thiếu file seed {FileName} trong '{dataPath}'.");
        }

        SeedAnalytics seed;
        try
        {
            seed = JsonSerializer.Deserialize<SeedAnalytics>(File.ReadAllText(file), Json)
                   ?? throw new InvalidOperationException($"{FileName} rỗng.");
        }
        catch (JsonException ex)
        {
            throw new InvalidOperationException($"{FileName} không đọc được: {ex.Message}", ex);
        }

        if (seed.MaxCarModels is < 0 or > 50)
        {
            throw new InvalidOperationException($"{FileName}: maxCarModels phải từ 0 đến 50.");
        }

        Validate(seed.Demo, "demo");
        Validate(seed.Dev, "dev");
        if (string.Equals(seed.Demo.BatchKey, seed.Dev.BatchKey, StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"{FileName}: demo.batchKey và dev.batchKey phải khác nhau.");
        }

        return seed;
    }

    private static void Validate(SeedEventBatch batch, string name)
    {
        string Fail(string message) => $"{FileName} ({name}): {message}";

        if (string.IsNullOrWhiteSpace(batch.BatchKey))
        {
            throw new InvalidOperationException(Fail("thiếu batchKey."));
        }

        if (batch.Days is < 1 or > MaxDays)
        {
            throw new InvalidOperationException(Fail($"days phải từ 1 đến {MaxDays}."));
        }

        if (batch.VisitorsPerDay.Min < 1 || batch.VisitorsPerDay.Max < batch.VisitorsPerDay.Min || batch.VisitorsPerDay.Max > 1000)
        {
            throw new InvalidOperationException(Fail("visitorsPerDay cần 1 <= min <= max <= 1000."));
        }

        if (batch.PagesPerVisit.Min < 1 || batch.PagesPerVisit.Max < batch.PagesPerVisit.Min || batch.PagesPerVisit.Max > 8)
        {
            throw new InvalidOperationException(Fail("pagesPerVisit cần 1 <= min <= max <= 8."));
        }

        if (batch.CarDetailRatio is < 0 or > 1)
        {
            throw new InvalidOperationException(Fail("carDetailRatio phải từ 0 đến 1."));
        }

        if (batch.Devices.Count == 0
            || batch.Devices.Any(d => !AllowedDevices.Contains(d.Key) || d.Value < 0)
            || batch.Devices.Values.Sum() <= 0)
        {
            throw new InvalidOperationException(Fail("devices chỉ gồm desktop, mobile, tablet với trọng số >= 0 và tổng > 0."));
        }

        if (batch.Paths.Count == 0
            || batch.Paths.Any(p => string.IsNullOrEmpty(p) || p[0] != '/' || p.Contains('?') || p.Contains('#')
                                    || p.Length > AnalyticsEvent.MaxPathLength))
        {
            throw new InvalidOperationException(Fail("paths phải có ít nhất một đường bắt đầu bằng '/', không có query/fragment."));
        }

        if (batch.ReferrerDomains.Count == 0
            || batch.ReferrerDomains.Any(d => d.Length > AnalyticsEvent.MaxReferrerDomainLength || d.Contains('/') || d.Any(char.IsWhiteSpace)))
        {
            throw new InvalidOperationException(Fail("referrerDomains cần ít nhất một giá trị (chuỗi rỗng = truy cập trực tiếp), chỉ là domain."));
        }
    }

    /// <summary>
    /// Sinh event của <paramref name="batch"/> cho các ngày <c>[today - Days, today - 1]</c> (giờ VN). Tất định: cùng đầu vào thì cùng
    /// danh sách, nên chạy lại là no-op. Mỗi lượt khách xem 1..N trang cách nhau 2 phút (cùng một visit, quy tắc 30:00).
    /// </summary>
    public static IReadOnlyList<GeneratedEvent> Generate(
        SeedEventBatch batch, DateOnly today, IReadOnlyList<(Guid Id, string Slug)> carModels)
    {
        var devices = batch.Devices.Where(d => d.Value > 0).OrderBy(d => d.Key, StringComparer.Ordinal).ToList();
        var totalWeight = devices.Sum(d => d.Value);
        var events = new List<GeneratedEvent>();

        for (var offset = batch.Days; offset >= 1; offset--)
        {
            var day = today.AddDays(-offset);
            var rng = new SplitMix(Hash64($"{batch.BatchKey}|{day:yyyy-MM-dd}"));
            var visitors = rng.Next(batch.VisitorsPerDay.Min, batch.VisitorsPerDay.Max);

            for (var i = 0; i < visitors; i++)
            {
                var visitor = GuidFrom($"{batch.BatchKey}|{day:yyyy-MM-dd}|{i}");
                var start = AnalyticsTime.StartOfDayUtc(day).AddHours(8).AddMinutes(rng.Next(0, 13 * 60 - 1)).AddSeconds(rng.Next(0, 59));
                var referrer = batch.ReferrerDomains[rng.Next(0, batch.ReferrerDomains.Count - 1)];
                var device = PickDevice(devices, totalWeight, rng.Next(0, totalWeight - 1));
                var pages = rng.Next(batch.PagesPerVisit.Min, batch.PagesPerVisit.Max);

                for (var p = 0; p < pages; p++)
                {
                    var at = start.AddMinutes(2 * p);
                    var path = batch.Paths[rng.Next(0, batch.Paths.Count - 1)];
                    events.Add(new GeneratedEvent(AnalyticsEvent.PageView, visitor, path, null, p == 0 ? referrer : string.Empty, device, at));
                }

                if (carModels.Count > 0 && rng.NextDouble() < batch.CarDetailRatio)
                {
                    var model = carModels[rng.Next(0, carModels.Count - 1)];
                    var at = start.AddMinutes(2 * pages);
                    var path = $"/cars/{model.Slug}";
                    events.Add(new GeneratedEvent(AnalyticsEvent.PageView, visitor, path, null, string.Empty, device, at));
                    events.Add(new GeneratedEvent(AnalyticsEvent.CarDetailView, visitor, path, model.Id, string.Empty, device, at.AddSeconds(1)));
                }
            }
        }

        return events;
    }

    private static string PickDevice(List<KeyValuePair<string, int>> devices, int totalWeight, int roll)
    {
        _ = totalWeight;
        foreach (var (name, weight) in devices)
        {
            if (roll < weight)
            {
                return name;
            }

            roll -= weight;
        }

        return devices[^1].Key;
    }

    private static Guid GuidFrom(string key) => new(MD5.HashData(Encoding.UTF8.GetBytes(key)));

    private static ulong Hash64(string key) => BitConverter.ToUInt64(SHA256.HashData(Encoding.UTF8.GetBytes(key)), 0);

    /// <summary>SplitMix64: bộ sinh số giả ngẫu nhiên cố định thuật toán (không đổi theo phiên bản .NET).</summary>
    private sealed class SplitMix
    {
        private ulong _state;

        public SplitMix(ulong seed) => _state = seed;

        private ulong NextU64()
        {
            var z = _state += 0x9E3779B97F4A7C15UL;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }

        /// <summary>Số nguyên trong <c>[min, max]</c> (hai biên gồm).</summary>
        public int Next(int min, int max) => min + (int)(NextU64() % (ulong)(max - min + 1));

        public double NextDouble() => (NextU64() >> 11) * (1.0 / (1UL << 53));
    }
}
