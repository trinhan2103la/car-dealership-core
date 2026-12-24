using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using CarDealership.CoreService.Audit;
using CarDealership.CoreService.Identity.Permissions;
using CarDealership.CoreService.Showrooms;
using Microsoft.AspNetCore.Authorization;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Domain.Repositories;
using AbpIdentityUser = Volo.Abp.Identity.IdentityUser;

namespace CarDealership.CoreService.Leads;

/// <summary>
/// Chuyển trạng thái Test_Drive_Appointment (Req 13). Cần <c>Leads.Manage</c>; lịch ngoài Showroom_Scope → 404. Bốn chuyển hợp
/// lệ; ngoài bảng hoặc vi phạm guard → 422 và KHÔNG ghi timestamp/lịch sử. Hai yêu cầu đồng thời cho cùng lịch: ConcurrencyStamp
/// bảo đảm đúng một thắng, yêu cầu còn lại 409 và không ghi timestamp (Req 13.9).
/// </summary>
[Authorize(AppPermissions.LeadsManage)]
public class TestDriveAdminAppService : LeadAppServiceBase, ITestDriveAdminAppService
{
    private readonly IRepository<Lead, Guid> _leads;
    private readonly IRepository<LeadHistory, Guid> _history;
    private readonly IRepository<AbpIdentityUser, Guid> _users;
    private readonly ShowroomScopeFilter _scope;
    private readonly IShowroomLookup _showrooms;
    private readonly IAuditTrail _audit;

    public TestDriveAdminAppService(
        IRepository<Lead, Guid> leads,
        IRepository<LeadHistory, Guid> history,
        IRepository<AbpIdentityUser, Guid> users,
        ShowroomScopeFilter scope,
        IShowroomLookup showrooms,
        IAuditTrail audit)
    {
        _leads = leads;
        _history = history;
        _users = users;
        _scope = scope;
        _showrooms = showrooms;
        _audit = audit;
    }

    public virtual async Task<LeadDetailDto> TransitionAsync(Guid id, TestDriveTransitionInput input)
    {
        var scope = await _scope.GetScopeAsync();
        var lead = await _leads.FindAsync(id) ?? throw new EntityNotFoundException(typeof(Lead), id);
        ShowroomScopeFilter.EnsureVisible(lead, scope);
        EnsureFresh(lead, input.ConcurrencyStamp);

        var now = NowUtc;
        var from = lead.Status;
        var before = LeadMapping.Snapshot(lead);
        string? note = null;
        lead.EnsureTestDriveTransitionAllowed(input.To);
        switch (input.To)
        {
            case LeadStatus.Confirmed:
                lead.Confirm(ToUtc(input.ConfirmedSlotAt), now, await OpeningHoursAsync(lead));
                break;
            case LeadStatus.Completed:
                lead.Complete(now);
                break;
            case LeadStatus.Cancelled:
                note = lead.Cancel(input.Reason, input.CancelSource, now);
                break;
            default:
                throw new InvalidOperationException("Đích không thuộc bảng chuyển trạng thái lái thử.");
        }

        await _leads.UpdateAsync(lead, autoSave: true);
        await _history.InsertAsync(LeadHistory.Transition(GuidGenerator.Create(), lead.Id, CurrentUser.Id, from, lead.Status, note, now), autoSave: true);
        await _audit.WriteAsync(AuditActions.ChangeStatus, LeadConsts.EntityType, lead.Id.ToString(), before, LeadMapping.Snapshot(lead, note));
        return await LeadDetailBuilder.BuildAsync(lead, scope, _leads, _history, _users, AsyncExecuter);
    }

    private async Task<IReadOnlyList<OpeningWindow>> OpeningHoursAsync(Lead lead)
    {
        if (lead.ShowroomId is not { } showroomId)
        {
            return Array.Empty<OpeningWindow>();
        }

        var showroom = await _showrooms.FindAsync(showroomId);
        return showroom is null ? Array.Empty<OpeningWindow>() : ToWindows(showroom.OpeningHours);
    }
}