using System.Linq;
using System.Threading.Tasks;
using CarDealership.CoreService.Identity.Permissions;
using Microsoft.AspNetCore.Authorization;

namespace CarDealership.CoreService.Identity;

/// <summary>
/// Ma trận Role × Permission (4 × 9) chỉ đọc (Req 15.12). Nguồn là <see cref="RolePermissionMatrix"/> (bảng seed cố định);
/// không có endpoint sửa. SalesStaff chỉ có <c>Leads.*</c> trong Showroom_Scope nên ô đó mang <c>Scope</c>.
/// </summary>
[Authorize(AppPermissions.UsersManage)]
public class RoleMatrixAppService : CoreServiceAppService, IRoleMatrixAppService
{
    public const string ShowroomScope = "Showroom_Scope";

    public virtual Task<RoleMatrixDto> GetAsync()
    {
        var dto = new RoleMatrixDto { Permissions = AppPermissions.All.ToList() };
        foreach (var role in AppRoles.All)
        {
            var granted = RolePermissionMatrix.PermissionsOf(role).ToHashSet();
            dto.Rows.Add(new RoleMatrixRowDto
            {
                Role = role,
                Cells = AppPermissions.All.Select(p => new RoleMatrixCellDto
                {
                    Permission = p,
                    Granted = granted.Contains(p),
                    Scope = role == AppRoles.SalesStaff && granted.Contains(p) && p.StartsWith("Leads.", System.StringComparison.Ordinal)
                        ? ShowroomScope
                        : null,
                }).ToList(),
            });
        }

        return Task.FromResult(dto);
    }
}