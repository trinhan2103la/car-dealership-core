using System;
using System.Collections.Generic;
using System.Linq;
using FsCheck;
using FsCheck.Fluent;
using Volo.Abp;
using Xunit;
using Check = FsCheck.Check;

namespace CarDealership.CoreService.Identity;

/// <summary>
/// Property (task 6.21, Req 15.6): với MỌI tập user, mọi thao tác đổi trạng thái/Role của MỘT user, thao tác chỉ bị chặn
/// khi và chỉ khi sau thao tác không còn SuperAdmin Active; và nếu trước thao tác đã có ít nhất một SuperAdmin Active thì
/// mọi thao tác được cho phép đều để lại ít nhất một (bất biến).
/// </summary>
public class SuperAdminGuardProperties
{
    private static Config Runs(int n) => Config.QuickThrowOnFailure.WithMaxTest(n);

    private sealed record Scenario(AdminUserState[] Users, int TargetIndex, bool ActiveAfter, bool SuperAdminAfter);

    private static readonly Arbitrary<Scenario> Scenarios = (
        from n in Gen.Choose(1, 6)
        from flags in Gen.Elements(new[] { (true, true), (true, false), (false, true), (false, false) }).ArrayOf(n)
        from target in Gen.Choose(0, n - 1)
        from active in Gen.Elements(true, false)
        from superAdmin in Gen.Elements(true, false)
        select new Scenario(
            flags.Select(f => new AdminUserState(Guid.NewGuid(), f.Item1, f.Item2)).ToArray(), target, active, superAdmin))
        .ToArbitrary();

    [Fact]
    public void Guard_blocks_exactly_when_no_active_super_admin_would_remain()
    {
        Check.One(Runs(500), Prop.ForAll(Scenarios, s =>
        {
            var target = s.Users[s.TargetIndex];
            // Mô hình tham chiếu viết độc lập: áp thao tác lên danh sách rồi đếm.
            var after = s.Users.Select((u, i) => i == s.TargetIndex ? new AdminUserState(u.UserId, s.ActiveAfter, s.SuperAdminAfter) : u);
            var expectRemaining = after.Count(u => u.IsActive && u.IsSuperAdmin);

            var blocked = false;
            try
            {
                SuperAdminGuard.EnsureOneRemains(s.Users, target.UserId, s.ActiveAfter, s.SuperAdminAfter);
            }
            catch (BusinessException)
            {
                blocked = true;
            }

            return blocked == (expectRemaining < 1)
                   && SuperAdminGuard.ActiveSuperAdminsAfter(s.Users, target.UserId, s.ActiveAfter, s.SuperAdminAfter) == expectRemaining;
        }));
    }

    [Fact]
    public void A_sequence_of_allowed_operations_never_reaches_zero_super_admins_once_one_exists()
    {
        Check.One(Runs(300), Prop.ForAll(Scenarios, Scenarios, (a, b) =>
        {
            var users = a.Users.ToList();
            if (!users.Any(u => u.IsActive && u.IsSuperAdmin))
            {
                return true;
            }

            // Áp tối đa 30 thao tác ngẫu nhiên có xác định, chỉ những thao tác guard cho phép.
            var rnd = new Random(HashCode.Combine(a.TargetIndex, b.TargetIndex, a.Users.Length));
            for (var step = 0; step < 30; step++)
            {
                var i = rnd.Next(users.Count);
                var active = rnd.Next(2) == 0;
                var sa = rnd.Next(2) == 0;
                try
                {
                    SuperAdminGuard.EnsureOneRemains(users, users[i].UserId, active, sa);
                    users[i] = users[i] with { IsActive = active, IsSuperAdmin = sa };
                }
                catch (BusinessException)
                {
                    // bị chặn: trạng thái giữ nguyên
                }

                if (!users.Any(u => u.IsActive && u.IsSuperAdmin))
                {
                    return false;
                }
            }

            return true;
        }));
    }
}