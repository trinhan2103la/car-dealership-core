using System;
using System.Linq;
using System.Threading.Tasks;
using CarDealership.CoreService.Audit;
using CarDealership.CoreService.Identity.Permissions;
using CarDealership.CoreService.Showrooms;
using Microsoft.AspNetCore.Authorization;
using Volo.Abp.Data;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Domain.Repositories;
using AbpIdentityUser = Volo.Abp.Identity.IdentityUser;

namespace CarDealership.CoreService.Leads;

/// <summary>
/// Đổi trạng thái và ghi chú Lead (Req 12.3–12.7). Cần <c>Leads.Manage</c> (thiếu → 403, không đổi dữ liệu). Lead ngoài
/// Showroom_Scope → 404 như không tồn tại. Mỗi thao tác thành công thêm ĐÚNG MỘT <see cref="LeadHistory"/> và một Audit_Log
/// trong cùng UoW; thao tác bị từ chối không thêm gì. Lệch <c>ConcurrencyStamp</c> → 409.
/// </summary>
[Authorize(AppPermissions.LeadsManage)]
public class LeadAdminAppService : LeadAppServiceBase, ILeadAdminAppService
{
    private readonly IRepository<Lead, Guid> _leads;
    private readonly IRepository<LeadHistory, Guid> _history;
    private readonly IRepository<AbpIdentityUser, Guid> _users;
    private readonly ShowroomScopeFilter _scope;
    private readonly IAuditTrail _audit;

    public LeadAdminAppService(
        IRepository<Lead, Guid> leads,
        IRepository<LeadHistory, Guid> history,
        IRepository<AbpIdentityUser, Guid> users,
        ShowroomScopeFilter scope,
        IAuditTrail audit)
    {
        _leads = leads;
        _history = history;
        _users = users;
        _scope = scope;
        _audit = audit;
    }

    public virtual async Task<LeadDetailDto> ChangeStatusAsync(Guid id, ChangeLeadStatusInput input)
    {
        var scope = await _scope.GetScopeAsync();
        var lead = await LoadAsync(id, scope);
        EnsureFresh(lead, input.ConcurrencyStamp);

        var from = lead.Status;
        var before = LeadMapping.Snapshot(lead);
        var reason = lead.ChangeStatus(input.To, input.Reason);
        await _leads.UpdateAsync(lead, autoSave: true);
        await _history.InsertAsync(LeadHistory.Transition(GuidGenerator.Create(), lead.Id, CurrentUser.Id, from, lead.Status, reason, NowUtc), autoSave: true);
        await _audit.WriteAsync(AuditActions.ChangeStatus, LeadConsts.EntityType, lead.Id.ToString(), before, LeadMapping.Snapshot(lead, reason));
        return await BuildAsync(lead, scope);
    }

    public virtual async Task<LeadDetailDto> AddNoteAsync(Guid id, AddLeadNoteInput input)
    {
        var scope = await _scope.GetScopeAsync();
        var lead = await LoadAsync(id, scope);
        var note = input.Note?.Trim() ?? string.Empty;
        if (note.Length is < LeadConsts.NoteMin or > LeadConsts.NoteMax)
        {
            new FieldErrors().Add("note", $"Ghi chú dài từ {LeadConsts.NoteMin} đến {LeadConsts.NoteMax} ký tự.").ThrowIfAny();
        }

        var count = await _history.CountAsync(h => h.LeadId == lead.Id && h.FromStatus == null && h.ToStatus == null);
        await _history.InsertAsync(LeadHistory.NoteAdded(GuidGenerator.Create(), lead.Id, CurrentUser.Id, note, NowUtc), autoSave: true);
        // Audit chỉ ghi SỐ ghi chú (nội dung ghi chú có thể chứa thông tin cá nhân của khách).
        await _audit.WriteAsync(
            AuditActions.Update,
            LeadConsts.EntityType,
            lead.Id.ToString(),
            new System.Collections.Generic.Dictionary<string, object?> { ["notes"] = count },
            new System.Collections.Generic.Dictionary<string, object?> { ["notes"] = count + 1 });
        return await BuildAsync(lead, scope);
    }

    private async Task<Lead> LoadAsync(Guid id, System.Collections.Generic.IReadOnlyList<Guid>? scope)
    {
        var lead = await _leads.FindAsync(id) ?? throw new EntityNotFoundException(typeof(Lead), id);
        ShowroomScopeFilter.EnsureVisible(lead, scope);
        return lead;
    }

    private Task<LeadDetailDto> BuildAsync(Lead lead, System.Collections.Generic.IReadOnlyList<Guid>? scope) =>
        LeadDetailBuilder.BuildAsync(lead, scope, _leads, _history, _users, AsyncExecuter);
}