using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Volo.Abp.Validation;

namespace CarDealership.CoreService.Showrooms.Seed;

/// <summary>Cấu hình seed Showroom demo. Chỉ <c>dev</c> và <c>demo</c> tạo dữ liệu; <c>prod</c> hoặc thiếu biến thì bỏ qua.</summary>
public class ShowroomSeedOptions
{
    public string? Environment { get; set; }

    /// <summary>Thư mục chứa <c>showrooms.json</c>. Mặc định: <c>seed/demo</c> cạnh file chạy (host copy vào output).</summary>
    public string DataPath { get; set; } = Path.Combine(AppContext.BaseDirectory, "seed", "demo");
}

// ---------------------------------------------------------------- showrooms.json

public sealed class SeedShowrooms
{
    public List<SeedShowroom> Showrooms { get; set; } = new();
}

public sealed class SeedShowroom
{
    public string Name { get; set; } = string.Empty;

    public string Address { get; set; } = string.Empty;

    public string Province { get; set; } = string.Empty;

    public string Phone { get; set; } = string.Empty;

    public string? Email { get; set; }

    /// <summary>Dạng gọn: khóa là tên ngày (<c>monday</c> … <c>sunday</c>), giá trị là <c>"HH:mm-HH:mm"</c> hoặc <c>"closed"</c>.</summary>
    public Dictionary<string, string> OpeningHours { get; set; } = new();

    public decimal? Latitude { get; set; }

    public decimal? Longitude { get; set; }
}

/// <summary>Đọc và kiểm toàn bộ dữ liệu seed TRƯỚC khi ghi bất cứ thứ gì. Lỗi nêu tên file và mục, không nêu nội dung nhạy cảm.</summary>
public static class ShowroomSeedLoader
{
    public const string FileName = "showrooms.json";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    /// <summary>Đọc <c>showrooms.json</c> và trả danh sách <see cref="ShowroomInput"/> đã qua validate của domain.</summary>
    public static IReadOnlyList<ShowroomInput> Load(string dataPath)
    {
        var file = Path.Combine(dataPath, FileName);
        if (!File.Exists(file))
        {
            throw new InvalidOperationException($"Thiếu file seed {FileName} trong '{dataPath}'.");
        }

        SeedShowrooms seed;
        try
        {
            seed = JsonSerializer.Deserialize<SeedShowrooms>(File.ReadAllText(file), Json)
                   ?? throw new InvalidOperationException($"{FileName} rỗng.");
        }
        catch (JsonException ex)
        {
            throw new InvalidOperationException($"{FileName} không đọc được: {ex.Message}", ex);
        }

        var inputs = new List<ShowroomInput>();
        var problems = new List<string>();
        for (var i = 0; i < seed.Showrooms.Count; i++)
        {
            var item = seed.Showrooms[i];
            var input = ToInput(item, problems, i);
            var errors = Showroom.Validate(input, out _);
            if (errors.Any)
            {
                problems.Add($"showrooms[{i}] ({item.Name}): {string.Join(", ", errors.Members)}");
            }

            inputs.Add(input);
        }

        var duplicates = inputs.GroupBy(i => i.Name?.Trim().ToLowerInvariant()).Where(g => g.Count() > 1).Select(g => g.Key);
        problems.AddRange(duplicates.Select(d => $"tên trùng trong {FileName}: {d}"));

        if (problems.Count > 0)
        {
            throw new InvalidOperationException($"{FileName} không hợp lệ: {string.Join("; ", problems)}");
        }

        return inputs;
    }

    private static ShowroomInput ToInput(SeedShowroom item, List<string> problems, int index)
    {
        var days = new List<DayHoursInput>();
        foreach (var (day, value) in item.OpeningHours)
        {
            if (string.Equals(value?.Trim(), "closed", StringComparison.OrdinalIgnoreCase))
            {
                days.Add(new DayHoursInput(day, true, null, null));
                continue;
            }

            var parts = value?.Split('-', 2);
            if (parts is not { Length: 2 })
            {
                problems.Add($"showrooms[{index}].openingHours.{day}: cần \"HH:mm-HH:mm\" hoặc \"closed\"");
                continue;
            }

            days.Add(new DayHoursInput(day, false, parts[0], parts[1]));
        }

        return new ShowroomInput(item.Name, item.Address, item.Province, item.Phone, item.Email, days, item.Latitude, item.Longitude);
    }

    /// <summary>
    /// Showroom giả cho môi trường <c>dev</c>: số lượng cố định, tên và số điện thoại tất định (chạy lại không sinh bản ghi mới).
    /// Số điện thoại là số giả <c>0900 000 0xx</c>, email dùng miền <c>example.com</c>.
    /// </summary>
    public static IReadOnlyList<ShowroomInput> DevFakes(int count = 5)
    {
        var provinces = new[] { "Hà Nội", "TP. Hồ Chí Minh", "Đà Nẵng", "Hải Phòng", "Cần Thơ" };
        var result = new List<ShowroomInput>();
        for (var n = 1; n <= count; n++)
        {
            var days = OpeningHours.WeekOrder
                .Select(d => d == DayOfWeek.Sunday && n % 2 == 1
                    ? new DayHoursInput(OpeningHours.DayName(d), true, null, null)
                    : new DayHoursInput(OpeningHours.DayName(d), false, "08:00", "17:30"))
                .ToList();
            result.Add(new ShowroomInput(
                $"Showroom Dev {n:00}",
                $"Số {n} Đường Demo",
                provinces[(n - 1) % provinces.Length],
                $"09000000{n:00}",
                $"dev{n:00}@example.com",
                days,
                null,
                null));
        }

        return result;
    }
}