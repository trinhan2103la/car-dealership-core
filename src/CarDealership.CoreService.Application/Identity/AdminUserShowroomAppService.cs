using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CarDealership.CoreService.Audit;
using CarDealership.CoreService.Identity.Permissions;
using CarDealership.CoreService.Showrooms;
using Microsoft.AspNetCore.Authorization;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;

namespace CarDealership.CoreService.Identity;

/// <summary>
/// Showroom_Scope của Admin_User (Req 11.5, 11.6). Cần <c>Users.Manage</c>. Thay THẾ toàn bộ scope trong một transaction
/// (UoW của request): bị từ chối ở bất kỳ bước nào thì scope hiện tại giữ nguyên. Ghi đúng một Audit_Log trên Admin_User.
/// </summary>
[Authorize(AppPermissions.UsersManage)]
public class AdminUserShowroomAppService : CoreServiceAppService, IAdminUserShowroomAppService
{
    private readonly IIdentityUserRepository _users;
    private readonly IRepository<Showroom, Guid> _showrooms;
    private readonly IRepository<UserShowroom> _scopes;
    private readonly IAuditTrail _audit;

    public AdminUserShowroomAppService(
        IIdentityUserRepository users,
        IRepository<Showroom, Guid> showrooms,
        IRepository<UserShowroom> scopes,
        IAuditTrail audit)
    {
        _users = users;
        _showrooms = showrooms;
        _scopes = scopes;
        _audit = audit;
    }

    public virtual async Task<UserShowroomsDto> GetAsync(Guid userId)
    {
        await EnsureUserAsync(userId);
        return ToDto(userId, await CurrentScopeAsync(userId));
    }

    public virtual async Task<UserShowroomsDto> ReplaceAsync(Guid userId, ReplaceUserShowroomsInput input)
    {
        var requested = ValidateRequested(input);

        await EnsureUserAsync(userId);
        var roles = await _users.GetRoleNamesAsync(userId);
        if (!roles.Contains(AppRoles.SalesStaff, StringComparer.Ordinal))
        {
            throw ShowroomExceptions.ScopeUserNotSalesStaff();
        }

        await EnsureShowroomsExistAsync(requested);

        var current = await _scopes.GetListAsync(x => x.UserId == userId);
        var before = ShowroomMapping.SortedIds(current.Select(c => c.ShowroomId));

        var toRemove = current.Where(c => !requested.Contains(c.ShowroomId)).ToList();
        var currentIds = current.Select(c => c.ShowroomId).ToHashSet();
        var toAdd = requested.Where(r => !currentIds.Contains(r)).Select(r => new UserShowroom(userId, r)).ToList();

        if (toRemove.Count > 0)
        {
            await _scopes.DeleteManyAsync(toRemove);
        }

        if (toAdd.Count > 0)
        {
            await _scopes.InsertManyAsync(toAdd);
        }

        var after = ShowroomMapping.SortedIds(requested);
        await _audit.WriteAsync(
            AuditActions.Update,
            ShowroomConsts.ScopeAuditEntityType,
            userId.ToString(),
            Snapshot(before),
            Snapshot(after));

        return ToDto(userId, after);
    }

    private static List<Guid> ValidateRequested(ReplaceUserShowroomsInput input)
    {
        var errors = new FieldErrors();
        var ids = input.ShowroomIds ?? new List<Guid>();

        if (ids.Count == 0)
        {
            errors.Add("showroomIds", "Cần gán ít nhất một Showroom.");
        }
        else if (ids.Count > ShowroomConsts.ScopeMaxCount)
        {
            errors.Add("showroomIds", $"Tối đa {ShowroomConsts.ScopeMaxCount} Showroom.");
        }
        else if (ids.Contains(Guid.Empty))
        {
            errors.Add("showroomIds", "Mã Showroom không hợp lệ.");
        }

        errors.ThrowIfAny();
        return ids.Distinct().ToList();
    }

    private async Task EnsureShowroomsExistAsync(List<Guid> requested)
    {
        var existing = (await _showrooms.GetListAsync(s => requested.Contains(s.Id))).Select(s => s.Id).ToHashSet();
        var errors = new FieldErrors();
        for (var i = 0; i < requested.Count; i++)
        {
            if (!existing.Contains(requested[i]))
            {
                errors.Add($"showroomIds[{i}]", "Showroom không tồn tại.");
            }
        }

        errors.ThrowIfAny();
    }

    private async Task EnsureUserAsync(Guid userId)
    {
        if (await _users.FindAsync(userId) is null)
        {
            throw new EntityNotFoundException(typeof(IdentityUser), userId);
        }
    }

    private async Task<Guid[]> CurrentScopeAsync(Guid userId) =>
        ShowroomMapping.SortedIds((await _scopes.GetListAsync(x => x.UserId == userId)).Select(r => r.ShowroomId));

    private static UserShowroomsDto ToDto(Guid userId, IEnumerable<Guid> ids) => new()
    {
        UserId = userId,
        ShowroomIds = ids.ToList(),
    };

    private static IReadOnlyDictionary<string, object?> Snapshot(Guid[] ids) => new Dictionary<string, object?>
    {
        ["showroomIds"] = ids.Select(i => i.ToString()).ToArray(),
    };
}