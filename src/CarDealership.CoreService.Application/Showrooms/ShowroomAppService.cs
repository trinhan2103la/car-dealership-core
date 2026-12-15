using System;
using System.Linq;
using System.Threading.Tasks;
using CarDealership.CoreService.Audit;
using CarDealership.CoreService.Catalog;
using CarDealership.CoreService.Identity.Permissions;
using CarDealership.CoreService.Text;
using Microsoft.AspNetCore.Authorization;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Authorization;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Domain.Repositories;

namespace CarDealership.CoreService.Showrooms;

/// <summary>
/// Quản trị Showroom (Req 11). Ghi cần <c>Showrooms.Manage</c>; đọc cần <c>Showrooms.Manage</c> hoặc <c>Leads.View</c>
/// (SalesStaff xem danh sách để lọc Lead). Mỗi thay đổi ghi ĐÚNG MỘT Audit_Log trong cùng UoW.
/// Insert/Update dùng <c>autoSave: true</c> để vi phạm UNIQUE của DB (tên trùng, kể cả đồng thời) nổ ra ngay tại đây
/// dưới dạng 409, TRƯỚC khi ghi audit.
/// </summary>
public class ShowroomAppService : CoreServiceAppService, IShowroomAppService
{
    private readonly IRepository<Showroom, Guid> _showrooms;
    private readonly IAuditTrail _audit;
    private readonly ShowroomStatusManager _statusManager;

    public ShowroomAppService(
        IRepository<Showroom, Guid> showrooms,
        IAuditTrail audit,
        ShowroomStatusManager statusManager)
    {
        _showrooms = showrooms;
        _audit = audit;
        _statusManager = statusManager;
    }

    public virtual async Task<PagedResultDto<ShowroomDto>> GetListAsync(ShowroomListInput input)
    {
        await EnsureCanReadAsync();
        var (skip, take) = CatalogPaging.Validate(input.Page, input.PageSize);

        var all = await _showrooms.GetListAsync();
        // Showroom ít (vài chục): lọc trong bộ nhớ để dùng chung VietnameseText.Normalize (tìm không dấu).
        var keyword = VietnameseText.Normalize(input.Keyword);
        var province = VietnameseText.Normalize(input.Province);
        var filtered = all
            .Where(s => input.Status is null || s.Status == input.Status)
            .Where(s => province.Length == 0 || VietnameseText.Normalize(s.Province) == province)
            .Where(s => keyword.Length == 0
                        || VietnameseText.Normalize(s.Name).Contains(keyword, StringComparison.Ordinal)
                        || VietnameseText.Normalize(s.Address).Contains(keyword, StringComparison.Ordinal))
            .OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(s => s.Id)
            .ToList();

        return new PagedResultDto<ShowroomDto>(
            filtered.Count,
            filtered.Skip(skip).Take(take).Select(ShowroomMapping.ToDto).ToList());
    }

    public virtual async Task<ShowroomDto> GetAsync(Guid id)
    {
        await EnsureCanReadAsync();
        return ShowroomMapping.ToDto(await _showrooms.GetAsync(id));
    }

    [Authorize(AppPermissions.ShowroomsManage)]
    public virtual async Task<ShowroomDto> CreateAsync(SaveShowroomInput input)
    {
        var showroom = new Showroom(
            GuidGenerator.Create(),
            ShowroomMapping.ToInput(input),
            input.Status ?? ShowroomStatus.Active);

        await _showrooms.InsertAsync(showroom, autoSave: true);
        await _audit.WriteAsync(AuditActions.Create, ShowroomConsts.EntityType, showroom.Id.ToString(), null, ShowroomMapping.Snapshot(showroom));
        return ShowroomMapping.ToDto(showroom);
    }

    [Authorize(AppPermissions.ShowroomsManage)]
    public virtual async Task<ShowroomDto> UpdateAsync(Guid id, SaveShowroomInput input)
    {
        var showroom = await _showrooms.GetAsync(id);
        var before = ShowroomMapping.Snapshot(showroom);
        ApplyConcurrencyStamp(showroom, input.ConcurrencyStamp);

        showroom.Update(ShowroomMapping.ToInput(input));

        await _showrooms.UpdateAsync(showroom, autoSave: true);
        await _audit.WriteAsync(AuditActions.Update, ShowroomConsts.EntityType, showroom.Id.ToString(), before, ShowroomMapping.Snapshot(showroom));
        return ShowroomMapping.ToDto(showroom);
    }

    [Authorize(AppPermissions.ShowroomsManage)]
    public virtual async Task<ShowroomDto> ChangeStatusAsync(Guid id, ChangeShowroomStatusInput input)
    {
        var showroom = await _showrooms.GetAsync(id);
        var before = ShowroomMapping.Snapshot(showroom);
        ApplyConcurrencyStamp(showroom, input.ConcurrencyStamp);

        await _statusManager.ChangeStatusAsync(showroom, input.Status, Clock.Now.ToUniversalTime());

        await _showrooms.UpdateAsync(showroom, autoSave: true);
        await _audit.WriteAsync(AuditActions.ChangeStatus, ShowroomConsts.EntityType, showroom.Id.ToString(), before, ShowroomMapping.Snapshot(showroom));
        return ShowroomMapping.ToDto(showroom);
    }

    /// <summary>Đọc: <c>Showrooms.Manage</c> hoặc <c>Leads.View</c>. Thiếu cả hai thì 403.</summary>
    private async Task EnsureCanReadAsync()
    {
        if (await AuthorizationService.IsGrantedAsync(AppPermissions.ShowroomsManage)
            || await AuthorizationService.IsGrantedAsync(AppPermissions.LeadsView))
        {
            return;
        }

        throw new AbpAuthorizationException("Thiếu quyền Showrooms.Manage hoặc Leads.View.");
    }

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