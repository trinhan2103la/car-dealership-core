using System;
using Volo.Abp.Domain.Entities.Auditing;

namespace CarDealership.CoreService.Settings;

/// <summary>
/// Dòng DUY NHẤT của <c>set_site_settings</c> (Req 16): toàn bộ Website_Setting trong cột <c>values jsonb</c>; <see cref="Replace"/> thay nguyên khối bằng giá trị đã qua validator.
/// Không dùng ABP Setting Management (key-value) vì nó không validate toàn phần và không có cờ công khai theo khóa.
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