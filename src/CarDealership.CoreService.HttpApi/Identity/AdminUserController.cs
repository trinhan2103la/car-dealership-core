using System;
using System.Threading.Tasks;
using CarDealership.CoreService.Controllers;
using Microsoft.AspNetCore.Mvc;
using Volo.Abp.Application.Dtos;

namespace CarDealership.CoreService.Identity;

/// <summary>
/// Quản trị Admin_User (chỉ BFF gọi). Quyền <c>Users.Manage</c> kiểm ở <c>AdminUserAppService</c>: 400 lỗi theo trường,
/// 403 thiếu quyền, 404 không tồn tại, 409 trùng email hoặc lệch phiên bản, 422 làm còn 0 SuperAdmin Active.
/// </summary>
[Route("api/app/admin-users")]
public class AdminUserController : CoreServiceController
{
    private readonly IAdminUserAppService _users;

    public AdminUserController(IAdminUserAppService users)
    {
        _users = users;
    }

    [HttpGet]
    public virtual Task<PagedResultDto<AdminUserDto>> GetListAsync([FromQuery] AdminUserListInput input) => _users.GetListAsync(input);

    [HttpGet("{id:guid}")]
    public virtual Task<AdminUserDto> GetAsync(Guid id) => _users.GetAsync(id);

    [HttpPost]
    public virtual Task<AdminUserDto> CreateAsync([FromBody] CreateAdminUserInput input) => _users.CreateAsync(input);

    [HttpPut("{id:guid}")]
    public virtual Task<AdminUserDto> UpdateAsync(Guid id, [FromBody] UpdateAdminUserInput input) => _users.UpdateAsync(id, input);

    [HttpPut("{id:guid}/roles")]
    public virtual Task<AdminUserDto> ReplaceRolesAsync(Guid id, [FromBody] ReplaceAdminUserRolesInput input) =>
        _users.ReplaceRolesAsync(id, input);

    [HttpPost("{id:guid}/deactivate")]
    public virtual Task<AdminUserDto> DeactivateAsync(Guid id) => _users.DeactivateAsync(id);

    [HttpPost("{id:guid}/activate")]
    public virtual Task<AdminUserDto> ActivateAsync(Guid id) => _users.ActivateAsync(id);
}