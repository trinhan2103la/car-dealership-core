using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CarDealership.CoreService.Identity.Permissions;
using CarDealership.CoreService.Showrooms;
using Microsoft.AspNetCore.Authorization;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Linq;
using AbpIdentityUser = Volo.Abp.Identity.IdentityUser;

namespace CarDealership.CoreService.Leads;

/// <summary>
/// Truy vấn Lead và lịch lái thử cho Admin_Portal (Req 12.8–12.13, 13.10, 13.11). Cần <c>Leads.View</c>. Danh sách che SĐT/email;
/// chi tiết đầy đủ chỉ khi trong phạm vi Showroom_Scope (ngoài phạm vi → 404 giống không tồn tại). Các bộ lọc kết hợp AND.
/// </summary>
[Authorize(AppPermissions.LeadsView)]
public class LeadQueryAppService : LeadAppServiceBase, ILeadQueryAppService
{
    private readonly IRepository<Lead, Guid> _leads;
    private readonly IRepository<LeadHistory, Guid> _history;
    private readonly IRepository<AbpIdentityUser, Guid> _users;
    private readonly ShowroomScopeFilter _scope;

    public LeadQueryAppService(
        IRepository<Lead, Guid> leads,
        IRepository<LeadHistory, Guid> history,
        IRepository<AbpIdentityUser, Guid> users,
        ShowroomScopeFilter scope)
    {
        _leads = leads;
        _history = history;
        _users = users;
        _scope = scope;
    }

    public virtual async Task<PagedResultDto<LeadListItemDto>> GetListAsync(LeadListInput input)
    {
        var (skip, take) = ValidatePaging(input.Page, input.PageSize, input.From, input.To);
        var scope = await _scope.GetScopeAsync();
        var query = ShowroomScopeFilter.Apply(await _leads.GetQueryableAsync(), scope)
            .Where(l => input.Type == null || l.Type == input.Type)
            .Where(l => input.Status == null || l.Status == input.Status)
            .Where(l => input.ShowroomId == null || l.ShowroomId == input.ShowroomId)
            .Where(l => input.CarModelId == null || l.CarModelId == input.CarModelId)
            .Where(l => input.IsPossibleDuplicate == null || l.IsPossibleDuplicate == input.IsPossibleDuplicate)
            .Where(l => input.From == null || l.CreationTime >= input.From)
            .Where(l => input.To == null || l.CreationTime <= input.To);
        return await PageAsync(query.OrderByDescending(l => l.CreationTime).ThenByDescending(l => l.Id), skip, take);
    }

    public virtual async Task<PagedResultDto<LeadListItemDto>> GetTestDriveListAsync(TestDriveListInput input)
    {
        var (skip, take) = ValidatePaging(input.Page, input.PageSize, input.From, input.To);
        var scope = await _scope.GetScopeAsync();
        var query = ShowroomScopeFilter.Apply(await _leads.GetQueryableAsync(), scope)
            .Where(l => l.Type == LeadType.TestDrive)
            .Where(l => input.Status == null || l.Status == input.Status)
            .Where(l => input.ShowroomId == null || l.ShowroomId == input.ShowroomId)
            .Where(l => input.CarModelId == null || l.CarModelId == input.CarModelId)
            .Where(l => input.From == null || (l.ConfirmedSlotAt ?? l.PreferredAt) >= input.From)
            .Where(l => input.To == null || (l.ConfirmedSlotAt ?? l.PreferredAt) <= input.To);
        return await PageAsync(query.OrderByDescending(l => l.ConfirmedSlotAt ?? l.PreferredAt).ThenByDescending(l => l.Id), skip, take);
    }

    public virtual async Task<LeadDetailDto> GetAsync(Guid id)
    {
        var scope = await _scope.GetScopeAsync();
        var lead = await _leads.FindAsync(id) ?? throw new EntityNotFoundException(typeof(Lead), id);
        ShowroomScopeFilter.EnsureVisible(lead, scope);
        return await LeadDetailBuilder.BuildAsync(lead, scope, _leads, _history, _users, AsyncExecuter);
    }

    private async Task<PagedResultDto<LeadListItemDto>> PageAsync(IQueryable<Lead> ordered, int skip, int take)
    {
        var total = await AsyncExecuter.CountAsync(ordered);
        var items = await AsyncExecuter.ToListAsync(ordered.Skip(skip).Take(take));
        return new PagedResultDto<LeadListItemDto>(total, items.Select(LeadMapping.ToListItem).ToList());
    }

    private static (int Skip, int Take) ValidatePaging(int page, int pageSize, DateTime? from, DateTime? to)
    {
        var errors = new FieldErrors();
        if (page < 1)
        {
            errors.Add("page", "Số trang bắt đầu từ 1.");
        }

        if (pageSize is < 1 or > LeadConsts.AdminPageSizeMax)
        {
            errors.Add("pageSize", $"Kích thước trang phải từ 1 đến {LeadConsts.AdminPageSizeMax}.");
        }

        if (from is not null && to is not null && from > to)
        {
            errors.Add("from", "Thời điểm bắt đầu phải trước hoặc bằng thời điểm kết thúc.");
        }

        errors.ThrowIfAny();
        return ((page - 1) * pageSize, pageSize);
    }
}

/// <summary>Dựng chi tiết Lead (lịch sử + Lead liên quan trong phạm vi được xem). Dùng chung với các service ghi.</summary>
internal static class LeadDetailBuilder
{
    public static async Task<LeadDetailDto> BuildAsync(
        Lead lead,
        IReadOnlyList<Guid>? scope,
        IRepository<Lead, Guid> leads,
        IRepository<LeadHistory, Guid> historyRepo,
        IRepository<AbpIdentityUser, Guid> users,
        IAsyncQueryableExecuter executer)
    {
        var rows = await executer.ToListAsync(
            (await historyRepo.GetQueryableAsync()).Where(h => h.LeadId == lead.Id).OrderBy(h => h.CreatedAt).ThenBy(h => h.Id));
        var actorIds = rows.Where(h => h.ActorId != null).Select(h => h.ActorId!.Value).Distinct().ToList();
        var emails = actorIds.Count == 0
            ? new Dictionary<Guid, string?>()
            : (await users.GetListAsync(u => actorIds.Contains(u.Id))).ToDictionary(u => u.Id, u => u.Email);
        var history = rows.Select(h => new LeadHistoryDto
        {
            Id = h.Id,
            CreatedAt = h.CreatedAt,
            ActorId = h.ActorId,
            ActorEmail = h.ActorId is { } a ? emails.GetValueOrDefault(a) : null,
            FromStatus = h.FromStatus,
            ToStatus = h.ToStatus,
            Note = h.Note,
        });

        var relatedIds = new List<Guid>();
        if (lead.DuplicateOfId is { } original)
        {
            relatedIds.Add(original);
        }

        var duplicatesOfThis = await leads.GetListAsync(l => l.DuplicateOfId == lead.Id);
        relatedIds.AddRange(duplicatesOfThis.Select(l => l.Id));
        var candidates = relatedIds.Count == 0
            ? new List<Lead>()
            : await leads.GetListAsync(l => relatedIds.Contains(l.Id));
        var related = candidates
            .Where(l => ShowroomScopeFilter.IsVisible(l, scope))
            .OrderBy(l => l.CreationTime)
            .Select(LeadMapping.ToRelated);

        return LeadMapping.ToDetail(lead, history, related);
    }
}