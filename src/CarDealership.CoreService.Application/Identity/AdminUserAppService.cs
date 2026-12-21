using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Threading.Tasks;
using CarDealership.CoreService.Audit;
using CarDealership.CoreService.Catalog;
using CarDealership.CoreService.Identity.Permissions;
using CarDealership.CoreService.Showrooms;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Data;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;
using AbpIdentityUser = Volo.Abp.Identity.IdentityUser;

namespace CarDealership.CoreService.Identity;

/// <summary>
/// Quản trị Admin_User (Req 15.5, 15.6, 17.1). Cần <c>Users.Manage</c>. Mỗi thay đổi ghi ĐÚNG MỘT Audit_Log trong cùng UoW
/// (mật khẩu không bao giờ vào audit). <see cref="SuperAdminGuard"/> chặn mọi thao tác làm còn 0 SuperAdmin Active.
/// Vô hiệu hóa lưu <c>IsActive = false</c>; <c>UserDeactivatedSessionRevoker</c> thu hồi session khi UoW commit.
/// </summary>
[Authorize(AppPermissions.UsersManage)]
public class AdminUserAppService : CoreServiceAppService, IAdminUserAppService
{
    private const int EmailMaxLength = 254;

    private readonly IRepository<AbpIdentityUser, Guid> _users;
    private readonly IIdentityRoleRepository _roles;
    private readonly IdentityUserManager _userManager;
    private readonly IRepository<UserShowroom> _scopes;
    private readonly IAuditTrail _audit;

    public AdminUserAppService(
        IRepository<AbpIdentityUser, Guid> users,
        IIdentityRoleRepository roles,
        IdentityUserManager userManager,
        IRepository<UserShowroom> scopes,
        IAuditTrail audit)
    {
        _users = users;
        _roles = roles;
        _userManager = userManager;
        _scopes = scopes;
        _audit = audit;
    }

    public virtual async Task<PagedResultDto<AdminUserDto>> GetListAsync(AdminUserListInput input)
    {
        var (skip, take) = CatalogPaging.Validate(input.Page, input.PageSize);
        if (input.Role is not null && !AppRoles.All.Contains(input.Role))
        {
            new FieldErrors().Add("role", "Role không hợp lệ.").ThrowIfAny();
        }

        var roleNames = await RoleNamesByIdAsync();
        var keyword = input.Keyword?.Trim();
        var all = (await _users.GetListAsync(includeDetails: true))
            .Select(u => ToDto(u, roleNames))
            .Where(u => input.IsActive is null || u.IsActive == input.IsActive)
            .Where(u => input.Role is null || u.Roles.Contains(input.Role))
            .Where(u => string.IsNullOrEmpty(keyword) || u.Email.Contains(keyword, StringComparison.OrdinalIgnoreCase))
            .OrderBy(u => u.Email, StringComparer.OrdinalIgnoreCase)
            .ThenBy(u => u.Id)
            .ToList();
        return new PagedResultDto<AdminUserDto>(all.Count, all.Skip(skip).Take(take).ToList());
    }

    public virtual async Task<AdminUserDto> GetAsync(Guid id) =>
        ToDto(await LoadAsync(id), await RoleNamesByIdAsync());

    public virtual async Task<AdminUserDto> CreateAsync(CreateAdminUserInput input)
    {
        var errors = new FieldErrors();
        var email = ValidateEmail(input.Email, errors);
        var roles = ValidateRoles(input.Roles, errors);
        var password = input.Password ?? string.Empty;
        if (password.Length < PasswordPolicy.MinLength || password.Length > PasswordPolicy.MaxLength)
        {
            errors.Add("password", $"Mật khẩu dài từ {PasswordPolicy.MinLength} đến {PasswordPolicy.MaxLength} ký tự.");
        }

        errors.ThrowIfAny();

        if (await _userManager.FindByEmailAsync(email) is not null)
        {
            throw DuplicateEmail();
        }

        var user = new AbpIdentityUser(GuidGenerator.Create(), email, email);
        user.SetEmailConfirmed(true);
        await RunAsync(() => _userManager.CreateAsync(user, password), "password");
        await RunAsync(() => _userManager.SetRolesAsync(user, roles), "roles");

        await _audit.WriteAsync(AuditActions.Create, AdminUserEntityType, user.Id.ToString(), null, Snapshot(email, user.IsActive, roles));
        return ToDto(await LoadAsync(user.Id), await RoleNamesByIdAsync());
    }

    public virtual async Task<AdminUserDto> UpdateAsync(Guid id, UpdateAdminUserInput input)
    {
        var errors = new FieldErrors();
        var email = ValidateEmail(input.Email, errors);
        errors.ThrowIfAny();

        var user = await LoadAsync(id);
        var roles = await RolesOfAsync(user);
        var before = Snapshot(user.Email!, user.IsActive, roles);
        if (!string.Equals(user.Email, email, StringComparison.OrdinalIgnoreCase))
        {
            var existing = await _userManager.FindByEmailAsync(email);
            if (existing is not null && existing.Id != id)
            {
                throw DuplicateEmail();
            }
        }

        user.ConcurrencyStamp = input.ConcurrencyStamp ?? user.ConcurrencyStamp;
        await RunAsync(() => _userManager.SetEmailAsync(user, email), "email");
        await RunAsync(() => _userManager.SetUserNameAsync(user, email), "email");
        await _audit.WriteAsync(AuditActions.Update, AdminUserEntityType, id.ToString(), before, Snapshot(email, user.IsActive, roles));
        return ToDto(await LoadAsync(id), await RoleNamesByIdAsync());
    }

    public virtual async Task<AdminUserDto> ReplaceRolesAsync(Guid id, ReplaceAdminUserRolesInput input)
    {
        var errors = new FieldErrors();
        var roles = ValidateRoles(input.Roles, errors);
        errors.ThrowIfAny();

        var user = await LoadAsync(id);
        var current = await RolesOfAsync(user);
        await EnsureSuperAdminRemainsAsync(user, user.IsActive, roles.Contains(AppRoles.SuperAdmin));

        var before = Snapshot(user.Email!, user.IsActive, current);
        var after = Snapshot(user.Email!, user.IsActive, roles);

        // Showroom_Scope chỉ có nghĩa với SalesStaff: gỡ Role này thì gỡ luôn scope để dữ liệu không mồ côi (Req 11.6).
        if (current.Contains(AppRoles.SalesStaff) && !roles.Contains(AppRoles.SalesStaff))
        {
            var scope = await _scopes.GetListAsync(x => x.UserId == id);
            if (scope.Count > 0)
            {
                before["showroomIds"] = scope.Select(s => s.ShowroomId.ToString()).OrderBy(s => s, StringComparer.Ordinal).ToArray();
                after["showroomIds"] = Array.Empty<string>();
                await _scopes.DeleteManyAsync(scope);
            }
        }

        if (!string.IsNullOrEmpty(input.ConcurrencyStamp))
        {
            user.ConcurrencyStamp = input.ConcurrencyStamp;
        }

        await RunAsync(() => _userManager.SetRolesAsync(user, roles), "roles");
        await _audit.WriteAsync(AuditActions.Update, AdminUserEntityType, id.ToString(), before, after);
        return ToDto(await LoadAsync(id), await RoleNamesByIdAsync());
    }

    public virtual Task<AdminUserDto> DeactivateAsync(Guid id) => SetActiveAsync(id, false);

    public virtual Task<AdminUserDto> ActivateAsync(Guid id) => SetActiveAsync(id, true);

    private async Task<AdminUserDto> SetActiveAsync(Guid id, bool active)
    {
        var user = await LoadAsync(id);
        if (user.IsActive == active)
        {
            return ToDto(user, await RoleNamesByIdAsync());
        }

        var roles = await RolesOfAsync(user);
        if (!active)
        {
            await EnsureSuperAdminRemainsAsync(user, false, roles.Contains(AppRoles.SuperAdmin));
        }

        var before = Snapshot(user.Email!, user.IsActive, roles);
        user.SetIsActive(active);
        await RunAsync(() => _userManager.UpdateAsync(user), "isActive");
        await _audit.WriteAsync(AuditActions.ChangeStatus, AdminUserEntityType, id.ToString(), before, Snapshot(user.Email!, active, roles));
        return ToDto(await LoadAsync(id), await RoleNamesByIdAsync());
    }

    private async Task EnsureSuperAdminRemainsAsync(AbpIdentityUser target, bool activeAfter, bool superAdminAfter)
    {
        var superAdminRole = await _roles.FindByNormalizedNameAsync(_userManager.NormalizeName(AppRoles.SuperAdmin));
        var states = new List<AdminUserState>();
        if (superAdminRole is not null)
        {
            var holders = await _users.GetListAsync(u => u.Roles.Any(r => r.RoleId == superAdminRole.Id), includeDetails: true);
            states.AddRange(holders.Select(u => new AdminUserState(u.Id, u.IsActive, true)));
        }

        SuperAdminGuard.EnsureOneRemains(states, target.Id, activeAfter, superAdminAfter);
    }

    private const string AdminUserEntityType = ShowroomConsts.ScopeAuditEntityType;

    private async Task<AbpIdentityUser> LoadAsync(Guid id) =>
        await _users.FindAsync(id, includeDetails: true) ?? throw new EntityNotFoundException(typeof(AbpIdentityUser), id);

    private async Task<Dictionary<Guid, string>> RoleNamesByIdAsync() =>
        (await _roles.GetListAsync()).ToDictionary(r => r.Id, r => r.Name);

    private async Task<List<string>> RolesOfAsync(AbpIdentityUser user)
    {
        var names = await RoleNamesByIdAsync();
        return SortedRoles(user.Roles.Select(r => names.GetValueOrDefault(r.RoleId)).OfType<string>());
    }

    private static List<string> SortedRoles(IEnumerable<string> roles) =>
        roles.Distinct().OrderBy(r => AppRoles.All.ToList().IndexOf(r)).ToList();

    private static AdminUserDto ToDto(AbpIdentityUser user, IReadOnlyDictionary<Guid, string> roleNames) => new()
    {
        Id = user.Id,
        Email = user.Email ?? string.Empty,
        IsActive = user.IsActive,
        Roles = SortedRoles(user.Roles.Select(r => roleNames.GetValueOrDefault(r.RoleId)).OfType<string>()),
        ConcurrencyStamp = user.ConcurrencyStamp ?? string.Empty,
        CreationTime = user.CreationTime,
        LastModificationTime = user.LastModificationTime,
    };

    private static string ValidateEmail(string? raw, FieldErrors errors)
    {
        var email = raw?.Trim() ?? string.Empty;
        if (email.Length == 0)
        {
            errors.Add("email", "Nhập email.");
        }
        else if (email.Length > EmailMaxLength || !new EmailAddressAttribute().IsValid(email))
        {
            errors.Add("email", "Email không hợp lệ.");
        }

        return email;
    }

    private static List<string> ValidateRoles(List<string>? raw, FieldErrors errors)
    {
        var roles = (raw ?? new List<string>()).Distinct().ToList();
        if (roles.Count == 0)
        {
            errors.Add("roles", "Cần ít nhất một Role.");
        }

        var unknown = roles.Where(r => !AppRoles.All.Contains(r)).ToList();
        if (unknown.Count > 0)
        {
            errors.Add("roles", $"Role không hợp lệ: {string.Join(", ", unknown)}.");
        }

        return SortedRoles(roles.Where(r => AppRoles.All.Contains(r)));
    }

    /// <summary>
    /// Chạy một thao tác của UserManager. Lệch ConcurrencyStamp → 409 (AbpDbConcurrencyException); lỗi khác của ABP Identity
    /// (độ phức tạp mật khẩu, trùng tên...) → lỗi theo trường (400), không lộ mã nội bộ.
    /// </summary>
    private static async Task RunAsync(Func<Task<IdentityResult>> operation, string member)
    {
        IdentityResult result;
        try
        {
            result = await operation();
        }
        catch (AbpIdentityResultException ex)
        {
            result = ex.IdentityResult;
        }

        if (result.Succeeded)
        {
            return;
        }

        if (result.Errors.Any(e => e.Code == nameof(IdentityErrorDescriber.ConcurrencyFailure)))
        {
            throw new AbpDbConcurrencyException("Dữ liệu đã bị thay đổi, tải lại và thử lại.");
        }

        var errors = new FieldErrors();
        foreach (var error in result.Errors)
        {
            errors.Add(member, error.Description);
        }

        errors.ThrowIfAny();
    }
    private static BusinessException DuplicateEmail() =>
        new BusinessException(AdminUserErrorCodes.DuplicateEmail, "Email đã được dùng.").WithData("field", "email");

    private static Dictionary<string, object?> Snapshot(string email, bool isActive, IReadOnlyList<string> roles) => new()
    {
        ["email"] = email,
        ["isActive"] = isActive,
        ["roles"] = roles.ToArray(),
    };
}