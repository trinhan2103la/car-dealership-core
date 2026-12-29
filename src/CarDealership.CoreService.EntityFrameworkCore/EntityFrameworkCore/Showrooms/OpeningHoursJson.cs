using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using CarDealership.CoreService.Showrooms;

namespace CarDealership.CoreService.EntityFrameworkCore.Showrooms;

/// <summary>
/// Chuyển <see cref="OpeningHours"/> ↔ mảng JSON của cột <c>opening_hours jsonb</c> (7 phần tử Thứ Hai → Chủ nhật, ngày đóng cửa không có <c>open</c>/<c>close</c>).
/// </summary>
internal static class OpeningHoursJson
{
    private sealed record Row(string Day, bool Closed, string? Open, string? Close);

    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
    };

    public static string Write(OpeningHours value) =>
        JsonSerializer.Serialize(
            value.Days.Select(d => new Row(
                OpeningHours.DayName(d.Day),
                d.Closed,
                d.Open is { } o ? OpeningHours.FormatTime(o) : null,
                d.Close is { } c ? OpeningHours.FormatTime(c) : null)),
            Options);

    public static OpeningHours Read(string json)
    {
        var rows = JsonSerializer.Deserialize<List<Row>>(json, Options)
                   ?? throw new InvalidOperationException("opening_hours rỗng.");
        return OpeningHours.FromDays(rows.Select(r =>
        {
            if (!OpeningHours.TryParseDay(r.Day, out var day))
            {
                throw new InvalidOperationException($"opening_hours có ngày không hợp lệ: '{r.Day}'.");
            }

            if (r.Closed)
            {
                return DayHours.ClosedAllDay(day);
            }

            if (!OpeningHours.TryParseTime(r.Open, out var open) || !OpeningHours.TryParseTime(r.Close, out var close))
            {
                throw new InvalidOperationException($"opening_hours có giờ không hợp lệ ở ngày '{r.Day}'.");
            }

            return DayHours.Between(day, open, close);
        }));
    }
}