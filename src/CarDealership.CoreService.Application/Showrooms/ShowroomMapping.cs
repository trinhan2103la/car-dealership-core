using System;
using System.Collections.Generic;
using System.Linq;

namespace CarDealership.CoreService.Showrooms;

/// <summary>Ánh xạ Showroom ↔ DTO và ảnh chụp cho Audit_Log.</summary>
internal static class ShowroomMapping
{
    public static List<DayHoursDto> ToDto(OpeningHours hours) =>
        hours.Days.Select(d => new DayHoursDto
        {
            Day = OpeningHours.DayName(d.Day),
            Closed = d.Closed,
            Open = d.Open is { } o ? OpeningHours.FormatTime(o) : null,
            Close = d.Close is { } c ? OpeningHours.FormatTime(c) : null,
        }).ToList();

    public static ShowroomDto ToDto(Showroom s) => new()
    {
        Id = s.Id,
        Name = s.Name,
        Address = s.Address,
        Province = s.Province,
        Phone = s.PhoneNormalized,
        Email = s.Email,
        OpeningHours = ToDto(s.OpeningHours),
        Latitude = s.Latitude,
        Longitude = s.Longitude,
        Status = s.Status,
        IsDemo = s.IsDemo,
        ConcurrencyStamp = s.ConcurrencyStamp,
        CreationTime = s.CreationTime,
        LastModificationTime = s.LastModificationTime,
    };

    public static PublicShowroomDto ToPublicDto(Showroom s) => new()
    {
        Id = s.Id,
        Name = s.Name,
        Address = s.Address,
        Province = s.Province,
        Phone = s.PhoneNormalized,
        Email = s.Email,
        OpeningHours = ToDto(s.OpeningHours),
        Latitude = s.Latitude,
        Longitude = s.Longitude,
    };

    public static ShowroomInput ToInput(SaveShowroomInput input) => new(
        input.Name,
        input.Address,
        input.Province,
        input.Phone,
        input.Email,
        input.OpeningHours?.Select(d => new DayHoursInput(d?.Day, d?.Closed ?? false, d?.Open, d?.Close)).ToList(),
        input.Latitude,
        input.Longitude);

    /// <summary>Ảnh chụp cho Audit_Log: giá trị đơn giản, giờ mở cửa là mảng 7 phần tử (so sánh theo nội dung).</summary>
    public static IReadOnlyDictionary<string, object?> Snapshot(Showroom s) => new Dictionary<string, object?>
    {
        ["name"] = s.Name,
        ["address"] = s.Address,
        ["province"] = s.Province,
        ["phone"] = s.PhoneNormalized,
        ["email"] = s.Email,
        ["openingHours"] = ToDto(s.OpeningHours),
        ["latitude"] = s.Latitude,
        ["longitude"] = s.Longitude,
        ["status"] = s.Status,
    };

    public static Guid[] SortedIds(IEnumerable<Guid> ids) => ids.Distinct().OrderBy(i => i).ToArray();
}