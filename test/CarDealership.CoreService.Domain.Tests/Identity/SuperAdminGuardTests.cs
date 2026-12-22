using System;
using System.Collections.Generic;
using System.Linq;
using Shouldly;
using Volo.Abp;
using Xunit;

namespace CarDealership.CoreService.Identity;

/// <summary>Task 6.20 (Req 15.6): quy tắc SuperAdmin cuối cùng.</summary>
public class SuperAdminGuardTests
{
    private static AdminUserState Admin(Guid id, bool active = true) => new(id, active, true);
    private static AdminUserState Other(Guid id) => new(id, true, false);

    [Fact]
    public void Deactivating_the_only_active_super_admin_is_rejected_with_422_code()
    {
        var me = Guid.NewGuid();
        var ex = Should.Throw<BusinessException>(() =>
            SuperAdminGuard.EnsureOneRemains(new[] { Admin(me), Other(Guid.NewGuid()) }, me, targetActiveAfter: false, targetSuperAdminAfter: true));
        ex.Code.ShouldBe(AdminUserErrorCodes.LastSuperAdmin);
    }

    [Fact]
    public void Removing_the_super_admin_role_from_the_only_one_is_rejected_even_for_yourself()
    {
        var me = Guid.NewGuid();
        Should.Throw<BusinessException>(() =>
            SuperAdminGuard.EnsureOneRemains(new[] { Admin(me) }, me, targetActiveAfter: true, targetSuperAdminAfter: false));
    }

    [Fact]
    public void An_inactive_second_super_admin_does_not_count()
    {
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        Should.Throw<BusinessException>(() =>
            SuperAdminGuard.EnsureOneRemains(new[] { Admin(a), Admin(b, active: false) }, a, false, true));
    }

    [Fact]
    public void Another_active_super_admin_allows_the_change()
    {
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        Should.NotThrow(() => SuperAdminGuard.EnsureOneRemains(new[] { Admin(a), Admin(b) }, a, false, true));
    }

    [Fact]
    public void Activating_or_promoting_a_user_never_reduces_the_count()
    {
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        SuperAdminGuard.ActiveSuperAdminsAfter(new[] { Admin(a) }, b, true, true).ShouldBe(2);
        SuperAdminGuard.ActiveSuperAdminsAfter(Array.Empty<AdminUserState>(), b, true, true).ShouldBe(1);
    }

    [Fact]
    public void Non_super_admin_changes_are_unaffected()
    {
        var a = Guid.NewGuid();
        var o = Guid.NewGuid();
        Should.NotThrow(() => SuperAdminGuard.EnsureOneRemains(new[] { Admin(a), Other(o) }, o, false, false));
    }
}