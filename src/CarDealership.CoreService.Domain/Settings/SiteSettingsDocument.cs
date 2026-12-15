using System;
using Volo.Abp.Domain.Entities.Auditing;

namespace CarDealership.CoreService.Settings;

/// <summary>
/// Dòng DUY NHẤT của <c>set_site_settings</c> (Req 16): toàn bộ Website_Setting trong một cột <c>values jsonb</c> theo schema
/// cố định. Lưu toàn bộ hoặc không gì: <see cref="Replace"/> thay nguyên khối bằng giá trị đã qua <see cref="SiteSettingsValidator"/>.
/// Có <c>concurrency_stamp</c> (Req 28.13, design). Không dùng ABP Setting Management (key-value) vì nó không có validate toàn
/// phần và cờ công khai theo khóa.
/// </summary>
public class SiteSettingsDocument : AuditedAggregateRoot<Guid>
{
    public SiteSettings Values { get; private set; } = SiteSettings.Empty;

    private SiteSettingsDocument()
    {
        // EF Core
    }

    public SiteSettingsDocument(SiteSettings values) : base(SiteSettingsConsts.SingletonId)
    {
        Values = values;
    }

    public void Replace(SiteSettings values)
    {
        Values = values;
    }
}