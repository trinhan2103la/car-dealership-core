using System;
using System.Threading.Tasks;
using CarDealership.CoreService.Controllers;
using CarDealership.CoreService.Showrooms;
using Microsoft.AspNetCore.Mvc;

namespace CarDealership.CoreService.Identity;

/// <summary>
/// Showroom_Scope của Admin_User (chỉ BFF gọi). Quyền <c>Users.Manage</c> kiểm ở <c>AdminUserShowroomAppService</c>:
/// 400 tập rỗng hoặc Showroom không tồn tại, 403 thiếu quyền, 404 user không tồn tại, 422 user không có Role SalesStaff.
/// </summary>
[Route("api/app/admin-users/{id:guid}/showrooms")]
public class AdminUserShowroomController : CoreServiceController
{
    private readonly IAdminUserShowroomAppService _scopes;

    public AdminUserShowroomController(IAdminUserShowroomAppService scopes)
    {
        _scopes = scopes;
    }

    [HttpGet]
    public virtual Task<UserShowroomsDto> GetAsync(Guid id) => _scopes.GetAsync(id);

    [HttpPut]
    public virtual Task<UserShowroomsDto> ReplaceAsync(Guid id, [FromBody] ReplaceUserShowroomsInput input) =>
        _scopes.ReplaceAsync(id, input);
}