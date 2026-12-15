using System;
using System.Threading.Tasks;
using CarDealership.CoreService.Audit;
using CarDealership.CoreService.Identity.Permissions;
using Microsoft.AspNetCore.Authorization;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Domain.Repositories;

namespace CarDealership.CoreService.Settings;

/// <summary>
/// Website_Setting (Req 16). Lưu TOÀN BỘ HOẶC KHÔNG GÌ: validate xong mới chạm DB, nên bị từ chối thì giá trị cũ giữ nguyên
/// (Req 16.4). Lưu có thay đổi ghi ĐÚNG MỘT Audit_Log trong cùng UoW (Req 16.10); lưu y hệt hoặc bị từ chối thì không ghi
/// (Req 16.11). Đọc bản công khai không cần phiên Admin (vẫn cần Edge key + Service_Credential ở Host).
/// </summary>
public class SiteSettingsAppService : CoreServiceAppService, ISiteSettingsAppService
{
    private readonly IRepository<SiteSettingsDocument, Guid> _documents;
    private readonly IAuditTrail _audit;

    public SiteSettingsAppService(IRepository<SiteSettingsDocument, Guid> documents, IAuditTrail audit)
    {
        _documents = documents;
        _audit = audit;
    }

    [Authorize(AppPermissions.SettingsManage)]
    public virtual async Task<SiteSettingsDto> GetAsync() => ToDto(await _documents.FindAsync(SiteSettingsConsts.SingletonId));

    [Authorize(AppPermissions.SettingsManage)]
    public virtual async Task<SiteSettingsDto> UpdateAsync(SaveSiteSettingsInput input)
    {
        // 1) Validate toàn phần TRƯỚC khi đọc/ghi DB: một khóa sai thì ném 400 liệt kê mọi khóa lỗi, không ghi gì.
        var next = SiteSettingsValidator.ValidateOrThrow(input.Values);

        var document = await _documents.FindAsync(SiteSettingsConsts.SingletonId);
        var before = SiteSettingsMapping.Snapshot(document?.Values ?? SiteSettings.Empty);
        var after = SiteSettingsMapping.Snapshot(next);

        // 2) Không có gì đổi: không ghi DB, không ghi audit (Req 16.11).
        if (document is null && SiteSettingsJson.Write(next) == SiteSettingsJson.Write(SiteSettings.Empty))
        {
            return ToDto(null);
        }

        if (document is not null && SiteSettingsJson.Write(document.Values) == SiteSettingsJson.Write(next))
        {
            return ToDto(document);
        }

        if (document is null)
        {
            document = new SiteSettingsDocument(next);
            await _documents.InsertAsync(document, autoSave: true);
        }
        else
        {
            ApplyConcurrencyStamp(document, input.ConcurrencyStamp);
            document.Replace(next);
            await _documents.UpdateAsync(document, autoSave: true);
        }

        await _audit.WriteAsync(
            AuditActions.Update, SiteSettingsConsts.EntityType, SiteSettingsConsts.SingletonId.ToString(), before, after);
        return ToDto(document);
    }

    public virtual async Task<PublicSiteSettingsDto> GetPublicAsync()
    {
        var document = await _documents.FindAsync(SiteSettingsConsts.SingletonId);
        return SiteSettingsMapping.ToPublicDto(document?.Values ?? SiteSettings.Empty);
    }

    private static SiteSettingsDto ToDto(SiteSettingsDocument? document) => new()
    {
        Values = SiteSettingsMapping.ToDto(document?.Values ?? SiteSettings.Empty),
        ConcurrencyStamp = document?.ConcurrencyStamp,
        LastModificationTime = document?.LastModificationTime ?? document?.CreationTime,
    };

    /// <summary>
    /// Có gửi stamp thì gán vào entity ĐÃ LOAD: ABP lấy giá trị này làm giá trị gốc khi so khớp ở UPDATE, nên lệch phiên bản
    /// thì EF ném lỗi xung đột (409). Quên gán bước này thì EF so với stamp vừa đọc và không bao giờ 409.
    /// </summary>
    private static void ApplyConcurrencyStamp(IHasConcurrencyStamp entity, string? stamp)
    {
        if (!string.IsNullOrEmpty(stamp))
        {
            entity.ConcurrencyStamp = stamp;
        }
    }
}