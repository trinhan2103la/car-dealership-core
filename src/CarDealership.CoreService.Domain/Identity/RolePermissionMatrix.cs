using System.Collections.Generic;
using CarDealership.CoreService.Identity.Permissions;

namespace CarDealership.CoreService.Identity;

/// <summary>
/// Ma trận Role × Permission được seed; Permission không liệt kê bị từ chối.
/// SalesStaff chỉ có Leads.View/Leads.Manage "trong Showroom_Scope": phạm vi dữ liệu do application service quyết định.
/// </summary>
public static class RolePermissionMatrix
{
    public static IReadOnlyList<string> PermissionsOf(string role) => role switch
    {
        AppRoles.SuperAdmin => AppPermissions.All,
        AppRoles.ContentEditor => new[]
        {
            AppPermissions.CatalogEdit, AppPermissions.CatalogPublish, AppPermissions.SettingsManage
        },
        AppRoles.SalesStaff => new[]
        {
            AppPermissions.LeadsView, AppPermissions.LeadsManage
        },
        AppRoles.Viewer => new[]
        {
            AppPermissions.AnalyticsView
        },
        _ => throw new KeyNotFoundException($"Role khong thuoc ma tran: {role}")
    };
}
