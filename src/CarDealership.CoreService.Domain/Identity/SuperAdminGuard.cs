using System;
using System.Collections.Generic;
using System.Linq;
using Volo.Abp;

namespace CarDealership.CoreService.Identity;

/// <summary>Trạng thái của một Admin_User, đủ để đếm SuperAdmin đang Active.</summary>
public readonly record struct AdminUserState(Guid UserId, bool IsActive, bool IsSuperAdmin);

/// <summary>
/// Quy tắc "SuperAdmin cuối cùng" (Req 15.6): mọi thao tác (vô hiệu hóa, gỡ Role SuperAdmin) phải để lại ít nhất một
/// SuperAdmin Active, kể cả khi người thực hiện tự làm lên chính mình. Hàm thuần, không đụng database.
/// </summary>
public static class SuperAdminGuard
{
    /// <summary>
    /// Số SuperAdmin Active SAU thao tác: mọi user khác <paramref name="targetId"/> giữ nguyên trạng thái, còn
    /// <paramref name="targetId"/> có trạng thái mới là (<paramref name="targetActiveAfter"/>, <paramref name="targetSuperAdminAfter"/>).
    /// </summary>
    public static int ActiveSuperAdminsAfter(
        IEnumerable<AdminUserState> users,
        Guid targetId,
        bool targetActiveAfter,
        bool targetSuperAdminAfter)
    {
        var others = users.Count(u => u.UserId != targetId && u.IsActive && u.IsSuperAdmin);
        return others + (targetActiveAfter && targetSuperAdminAfter ? 1 : 0);
    }

    /// <summary>Ném 422 <see cref="AdminUserErrorCodes.LastSuperAdmin"/> nếu thao tác không để lại SuperAdmin Active nào.</summary>
    public static void EnsureOneRemains(
        IEnumerable<AdminUserState> users,
        Guid targetId,
        bool targetActiveAfter,
        bool targetSuperAdminAfter)
    {
        if (ActiveSuperAdminsAfter(users, targetId, targetActiveAfter, targetSuperAdminAfter) < 1)
        {
            throw new BusinessException(
                AdminUserErrorCodes.LastSuperAdmin,
                "Không thể thực hiện: hệ thống phải còn ít nhất một SuperAdmin đang hoạt động.");
        }
    }
}