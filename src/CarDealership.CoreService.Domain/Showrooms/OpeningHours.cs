using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace CarDealership.CoreService.Showrooms;

/// <summary>
/// Giờ mở cửa một ngày (giờ địa phương của Showroom). Đóng cửa cả ngày thì <see cref="Open"/> và <see cref="Close"/> là null;
/// ngược lại cả hai có giá trị và <c>Open &lt; Close</c> (Req 11.2).
/// </summary>
public sealed record DayHours(DayOfWeek Day, bool Closed, TimeOnly? Open, TimeOnly? Close)
{
    public static DayHours ClosedAllDay(DayOfWeek day) => new(day, true, null, null);

    public static DayHours Between(DayOfWeek day, TimeOnly open, TimeOnly close) => new(day, false, open, close);
}

/// <summary>Dữ liệu thô của một ngày từ request: tên ngày tiếng Anh viết thường, giờ dạng <c>HH:mm</c>.</summary>
public sealed record DayHoursInput(string? Day, bool Closed, string? Open, string? Close);

/// <summary>Kết quả <see cref="OpeningHours.Create"/>: có <see cref="Value"/> khi và chỉ khi không có lỗi nào.</summary>
public sealed record OpeningHoursResult(OpeningHours? Value, FieldErrors Errors);

/// <summary>
/// Value object giờ mở cửa đủ 7 ngày (thứ Hai → Chủ nhật), bất biến (Req 11.2, 11.3).
/// <see cref="Create"/> không dừng ở lỗi đầu tiên: liệt kê MỌI ngày không hợp lệ (thiếu, trùng, giờ sai định dạng,
/// mở bằng hoặc sau đóng), mỗi lỗi gắn tên trường <c>openingHours.&lt;ngày&gt;</c>.
/// </summary>
public sealed class OpeningHours : IEquatable<OpeningHours>
{
    public const string TimeFormat = "HH:mm";
    public const string DefaultMember = "openingHours";

    /// <summary>Thứ tự cố định của 7 ngày: Thứ Hai trước, Chủ nhật cuối.</summary>
    public static readonly IReadOnlyList<DayOfWeek> WeekOrder = new[]
    {
        DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday,
        DayOfWeek.Friday, DayOfWeek.Saturday, DayOfWeek.Sunday,
    };

    public IReadOnlyList<DayHours> Days { get; }

    private OpeningHours(IReadOnlyList<DayHours> days)
    {
        Days = days;
    }

    /// <summary>Tên ngày dùng trong JSON và tên trường lỗi: <c>monday</c> … <c>sunday</c>.</summary>
    public static string DayName(DayOfWeek day) => day.ToString().ToLowerInvariant();

    public static bool TryParseDay(string? name, out DayOfWeek day)
    {
        foreach (var candidate in WeekOrder)
        {
            if (string.Equals(name?.Trim(), DayName(candidate), StringComparison.OrdinalIgnoreCase))
            {
                day = candidate;
                return true;
            }
        }

        day = default;
        return false;
    }

    /// <summary>Lịch cố định mọi ngày cùng một khung giờ (tiện cho seed và test).</summary>
    public static OpeningHours Uniform(TimeOnly open, TimeOnly close) =>
        FromDays(WeekOrder.Select(d => DayHours.Between(d, open, close)));

    /// <summary>
    /// Dựng từ dữ liệu đã chuẩn hóa (đọc từ DB hoặc code gọi). Ném <see cref="ArgumentException"/> nếu vi phạm bất biến:
    /// đây là lỗi lập trình hoặc dữ liệu hỏng, không phải lỗi nhập liệu.
    /// </summary>
    public static OpeningHours FromDays(IEnumerable<DayHours> days)
    {
        var list = days.ToList();
        var byDay = list.GroupBy(d => d.Day).ToDictionary(g => g.Key, g => g.ToList());
        if (list.Count != 7 || WeekOrder.Any(d => !byDay.TryGetValue(d, out var one) || one.Count != 1))
        {
            throw new ArgumentException("Giờ mở cửa phải đủ đúng 7 ngày, mỗi ngày một lần.", nameof(days));
        }

        foreach (var d in list)
        {
            var valid = d.Closed
                ? d.Open is null && d.Close is null
                : d.Open is not null && d.Close is not null && d.Open < d.Close;
            if (!valid)
            {
                throw new ArgumentException($"Giờ mở cửa của {DayName(d.Day)} không hợp lệ.", nameof(days));
            }
        }

        return new OpeningHours(WeekOrder.Select(d => byDay[d][0]).ToList());
    }

    /// <summary>Validate và dựng từ dữ liệu thô. <paramref name="member"/> là tiền tố tên trường lỗi.</summary>
    public static OpeningHoursResult Create(IEnumerable<DayHoursInput>? input, string member = DefaultMember)
    {
        var errors = new FieldErrors();
        var seen = new Dictionary<DayOfWeek, DayHours>();
        var invalidDays = new HashSet<DayOfWeek>();
        var items = input?.ToList() ?? new List<DayHoursInput>();

        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i];
            if (item is null || !TryParseDay(item.Day, out var day))
            {
                errors.Add($"{member}[{i}].day", "Tên ngày không hợp lệ (monday … sunday).");
                continue;
            }

            if (seen.ContainsKey(day) || invalidDays.Contains(day))
            {
                if (seen.Remove(day))
                {
                    invalidDays.Add(day);
                }

                errors.Add($"{member}.{DayName(day)}", "Ngày này được khai báo nhiều lần.");
                continue;
            }

            var parsed = ParseDay(day, item, out var message);
            if (parsed is null)
            {
                invalidDays.Add(day);
                errors.Add($"{member}.{DayName(day)}", message!);
            }
            else
            {
                seen[day] = parsed;
            }
        }

        foreach (var day in WeekOrder)
        {
            if (!seen.ContainsKey(day) && !invalidDays.Contains(day))
            {
                errors.Add($"{member}.{DayName(day)}", "Thiếu giờ mở cửa của ngày này.");
            }
        }

        return errors.Any
            ? new OpeningHoursResult(null, errors)
            : new OpeningHoursResult(new OpeningHours(WeekOrder.Select(d => seen[d]).ToList()), errors);
    }

    private static DayHours? ParseDay(DayOfWeek day, DayHoursInput item, out string? message)
    {
        message = null;
        if (item.Closed)
        {
            return DayHours.ClosedAllDay(day);
        }

        if (!TryParseTime(item.Open, out var open) || !TryParseTime(item.Close, out var close))
        {
            message = $"Giờ mở và giờ đóng phải có dạng {TimeFormat} (00:00 – 23:59), hoặc đánh dấu đóng cửa cả ngày.";
            return null;
        }

        if (open >= close)
        {
            message = "Giờ mở cửa phải trước giờ đóng cửa.";
            return null;
        }

        return DayHours.Between(day, open, close);
    }

    public static bool TryParseTime(string? value, out TimeOnly time) =>
        TimeOnly.TryParseExact(value?.Trim(), TimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out time);

    public static string FormatTime(TimeOnly time) => time.ToString(TimeFormat, CultureInfo.InvariantCulture);

    public DayHours For(DayOfWeek day) => Days.First(d => d.Day == day);

    /// <summary>
    /// Showroom mở cửa tại <paramref name="localDateTime"/> (giờ địa phương Asia/Ho_Chi_Minh, người gọi đã đổi)?
    /// Mở cửa trong nửa khoảng <c>[mở, đóng)</c>; ngày đóng cửa luôn false. Dùng cho P6 (đặt lịch lái thử).
    /// </summary>
    public bool IsOpenAt(DateTime localDateTime)
    {
        var hours = For(localDateTime.DayOfWeek);
        if (hours.Closed)
        {
            return false;
        }

        var time = TimeOnly.FromDateTime(localDateTime);
        return time >= hours.Open && time < hours.Close;
    }

    public bool Equals(OpeningHours? other) => other is not null && Days.SequenceEqual(other.Days);

    public override bool Equals(object? obj) => Equals(obj as OpeningHours);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        foreach (var d in Days)
        {
            hash.Add(d);
        }

        return hash.ToHashCode();
    }
}