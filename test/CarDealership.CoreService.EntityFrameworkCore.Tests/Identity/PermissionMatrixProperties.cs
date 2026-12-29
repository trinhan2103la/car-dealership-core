using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using FsCheck;
using FsCheck.Fluent;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.Security.Claims;
using Xunit;

namespace CarDealership.CoreService.EntityFrameworkCore.Identity;

/// <summary>
/// Property 17 (task 2.6, Req 15.4, 15.14): với một tập Role con bất kỳ (gồm Role lạ không được seed, Role lặp lại, viết sai
/// hoa/thường) và một Permission bất kỳ (gồm tên không tồn tại), <see cref="PermissionChecker"/> THẬT trên PostgreSQL thật cho phép
/// khi và chỉ khi Permission nằm trong HỢP các grant của các Role đã seed. Mô hình tham chiếu viết tay theo Req 15.4, không đọc
/// <c>RolePermissionMatrix</c>. Số vòng giảm (DB): 200.
/// </summary>
[Collection(CoreServiceTestConsts.CollectionDefinitionName)]
[Trait("Category", "Integration")]
public class PermissionMatrixProperties : CoreServiceEntityFrameworkCoreTestBase
{
    private const int Rounds = 200;

    private static readonly string[] AllPermissions =
    {
        "Catalog.Edit", "Catalog.Publish", "Leads.View", "Leads.Manage", "Showrooms.Manage",
        "Users.Manage", "Settings.Manage", "AuditLog.View", "Analytics.View",
    };

    private static readonly Dictionary<string, string[]> Reference = new(StringComparer.Ordinal)
    {
        ["SuperAdmin"] = AllPermissions,
        ["ContentEditor"] = new[] { "Catalog.Edit", "Catalog.Publish", "Settings.Manage" },
        ["SalesStaff"] = new[] { "Leads.View", "Leads.Manage" },
        ["Viewer"] = new[] { "Analytics.View" },
    };

    // Role lạ: "admin" của template ABP, tên viết sai hoa/thường (role ABP phân biệt hoa/thường), rỗng.
    private static readonly string[] RolePool = { "SuperAdmin", "ContentEditor", "SalesStaff", "Viewer", "admin", "superadmin", "viewer", "Guest" };
    private static readonly string[] PermissionPool = AllPermissions.Concat(new[] { "Catalog.Delete", "AbpIdentity.Users" }).ToArray();

    private static bool Expected(IEnumerable<string> roles, string permission) =>
        roles.Any(r => Reference.TryGetValue(r, out var granted) && granted.Contains(permission));

    [Fact]
    public async Task Granted_if_and_only_if_some_seeded_role_grants_it()
    {
        var gen =
            from roles in Gen.Elements(RolePool).ArrayOf().Select(a => a.Take(5).ToArray())
            from permission in Gen.Elements(PermissionPool)
            select (roles, permission);

        foreach (var (roles, permission) in gen.Sample(Rounds, 8))
        {
            var granted = await IsGrantedAsync(roles, permission);
            granted.ShouldBe(Expected(roles, permission), $"roles=[{string.Join(",", roles)}] × {permission}");
        }
    }

    // CoreServiceTestBaseModule bật AddAlwaysAllowAuthorization(): phải dùng PermissionChecker THẬT của ABP.
    private IPermissionChecker RealChecker() =>
        ActivatorUtilities.CreateInstance<PermissionChecker>(ServiceProvider);

    private async Task<bool> IsGrantedAsync(IEnumerable<string> roles, string permission)
    {
        var accessor = GetRequiredService<ICurrentPrincipalAccessor>();
        var claims = new List<Claim>
        {
            new(AbpClaimTypes.UserId, Guid.NewGuid().ToString()),
            new(AbpClaimTypes.UserName, "matrix-property-user"),
        };
        claims.AddRange(roles.Select(r => new Claim(AbpClaimTypes.Role, r)));
        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, "test", AbpClaimTypes.UserName, AbpClaimTypes.Role));
        using (accessor.Change(principal))
        {
            return await WithUnitOfWorkAsync(() => RealChecker().IsGrantedAsync(permission));
        }
    }
}
