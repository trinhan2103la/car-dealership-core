using System;
using System.Collections.Generic;
using System.Linq;

namespace CarDealership.CoreService.Leads;

/// <summary>Giờ mở cửa một ngày dưới dạng thuần của Leads (không phụ thuộc module Showrooms). Giờ địa phương Asia/Ho_Chi_Minh.</summary>
public sealed record OpeningWindow(DayOfWeek Day, bool Closed, TimeOnly? Open, TimeOnly? Close);

/// <summary>
/// Quy tắc thời điểm lái thử (Req 5.5, 13.3). Asia/Ho_Chi_Minh là UTC+7 cố định, không có giờ mùa hè, nên dùng offset
/// cố định thay vì tra tzdata: image Docker tối giản không có tzdata vẫn cho kết quả đúng.
/// </summary>
public static class TestDriveWindow
{
    public static readonly TimeSpan LocalOffset = TimeSpan.FromHours(7);

    /// <summary>Giờ địa phương (Kind = Unspecified) của một thời điểm UTC.</summary>
    public static DateTime ToLocal(DateTime utc) => DateTime.SpecifyKind(utc.ToUniversalTime() + LocalOffset, DateTimeKind.Unspecified);

    /// <summary>
    /// Thời điểm nằm trong giờ mở cửa của ngày địa phương tương ứng, GỒM giờ mở và giờ đóng. Ngày đóng cửa cả ngày → false.
    /// </summary>
    public static bool IsWithinOpeningHours(DateTime utc, IReadOnlyList<OpeningWindow> hours)
    {
        var local = ToLocal(utc);
        var day = hours.FirstOrDefault(h => h.Day == local.DayOfWeek);
        if (day is null || day.Closed || day.Open is null || day.Close is null)
        {
            return false;
        }

        var t = TimeOnly.FromDateTime(local);
        return t >= day.Open.Value && t <= day.Close.Value;
    }

    public enum Problem
    {
        None,
        TooSoon,
        TooFar,
        OutsideOpeningHours,
    }

    /// <summary>Kiểm cửa sổ [now+24h, now+60 ngày] (gồm hai biên) rồi giờ mở cửa.</summary>
    public static Problem Check(DateTime preferredUtc, DateTime nowUtc, IReadOnlyList<OpeningWindow> hours)
    {
        if (preferredUtc < nowUtc + LeadConsts.TestDriveMinLead)
        {
            return Problem.TooSoon;
        }

        if (preferredUtc > nowUtc + LeadConsts.TestDriveMaxLead)
        {
            return Problem.TooFar;
        }

        return IsWithinOpeningHours(preferredUtc, hours) ? Problem.None : Problem.OutsideOpeningHours;
    }

    public static string Describe(Problem problem) => problem switch
    {
        Problem.TooSoon => "Thời điểm lái thử phải cách hiện tại ít nhất 24 giờ.",
        Problem.TooFar => "Thời điểm lái thử không được quá 60 ngày kể từ hiện tại.",
        Problem.OutsideOpeningHours => "Thời điểm lái thử phải nằm trong giờ mở cửa của showroom.",
        _ => string.Empty,
    };
}