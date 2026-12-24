using System;
using System.Collections.Generic;
using System.Linq;
using CarDealership.CoreService.Showrooms;

namespace CarDealership.CoreService.Leads;

/// <summary>Nền chung của các application service Leads: thời điểm UTC và ánh xạ giờ mở cửa Showroom → <see cref="OpeningWindow"/>.</summary>
public abstract class LeadAppServiceBase : CoreServiceAppService
{
    protected DateTime NowUtc => DateTime.SpecifyKind(Clock.Now.ToUniversalTime(), DateTimeKind.Utc);

    /// <summary>Tên ngày tiếng Anh viết thường (<c>monday</c>…) và giờ <c>HH:mm</c> của Showroom → giờ địa phương thuần của Leads.</summary>
    protected static IReadOnlyList<OpeningWindow> ToWindows(IEnumerable<DayHoursDto> hours) =>
        hours
            .Where(h => Enum.TryParse<DayOfWeek>(h.Day, ignoreCase: true, out _))
            .Select(h => new OpeningWindow(
                Enum.Parse<DayOfWeek>(h.Day!, ignoreCase: true),
                h.Closed,
                TimeOnly.TryParse(h.Open, out var o) ? o : null,
                TimeOnly.TryParse(h.Close, out var c) ? c : null))
            .ToList();

    protected static DateTime? ToUtc(DateTimeOffset? value) => value?.UtcDateTime;
    /// <summary>
    /// Có <paramref name="stamp"/> mà lệch bản đang lưu → 409 NGAY, trước khi kiểm bảng chuyển trạng thái, để người thua trong
    /// hai thao tác đồng thời luôn nhận 409 (Req 13.9) chứ không phải 422. Khớp thì gán lại để UPDATE so đúng bản gốc.
    /// </summary>
    protected static void EnsureFresh(Lead lead, string? stamp)
    {
        if (string.IsNullOrEmpty(stamp))
        {
            return;
        }
        if (!string.Equals(stamp, lead.ConcurrencyStamp, StringComparison.Ordinal))
        {
            throw new Volo.Abp.Data.AbpDbConcurrencyException("Lead đã được người khác thay đổi; tải lại rồi thử lại.");
        }
    }
}