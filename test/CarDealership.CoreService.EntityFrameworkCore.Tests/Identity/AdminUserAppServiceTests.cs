using System;
using System.Linq;
using System.Threading.Tasks;
using CarDealership.CoreService.Audit;
using CarDealership.CoreService.Identity.Sessions;
using Volo.Abp.Data;
using AbpDbConcurrencyException = Volo.Abp.Data.AbpDbConcurrencyException;
using CarDealership.CoreService.Showrooms;
using Microsoft.EntityFrameworkCore;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Validation;
using Xunit;
using AbpIdentityUser = Volo.Abp.Identity.IdentityUser;

namespace CarDealership.CoreService.Identity;

/// <summary>Task 6.20 (Req 15.5, 15.6, 17.1): quản trị Admin_User, SuperAdmin cuối cùng, thu hồi session, audit.</summary>
[Collection(CoreServiceTestConsts.CollectionDefinitionName)]
[Trait("Category", "Integration")]
public class AdminUserAppServiceTests : AdminTestBase
{
    private IAdminUserAppService Users => GetRequiredService<IAdminUserAppService>();

    private Task<AdminUserDto> CreateAsync(string email, params string[] roles) =>
        AsAdminAsync(() => Users.CreateAsync(new CreateAdminUserInput { Email = email, Password = GoodPassword, Roles = roles.ToList() }));

    /// <summary>Đảm bảo user <paramref name="id"/> là SuperAdmin Active DUY NHẤT: vô hiệu hóa mọi SuperAdmin khác trực tiếp ở DB.</summary>
    private async Task MakeSoleSuperAdminAsync(Guid id)
    {
        await WithDbAsync(async db =>
        {
            var roleId = await db.Roles.Where(r => r.Name == AppRoles.SuperAdmin).Select(r => r.Id).SingleAsync();
            var holders = await db.Users.Where(u => u.Id != id && u.Roles.Any(r => r.RoleId == roleId)).ToListAsync();
            foreach (var u in holders)
            {
                u.SetIsActive(false);
            }

            await db.SaveChangesAsync();
            return 0;
        });
    }

    [Fact]
    public async Task Create_stores_user_roles_and_writes_one_audit_without_the_password()
    {
        var dto = await CreateAsync("new.staff@example.com", AppRoles.SalesStaff, AppRoles.Viewer);

        dto.Email.ShouldBe("new.staff@example.com");
        dto.IsActive.ShouldBeTrue();
        dto.Roles.ShouldBe(new[] { AppRoles.SalesStaff, AppRoles.Viewer });

        var entries = await AuditEntriesAsync(dto.Id.ToString(), "AdminUser");
        entries.Count.ShouldBe(1);
        entries[0].Action.ShouldBe(AuditActions.Create);
        entries[0].Changes.ShouldNotContain(GoodPassword);
        entries[0].Changes.ToLowerInvariant().ShouldNotContain("password");
    }

    [Fact]
    public async Task Create_rejects_duplicate_email_case_insensitively_with_409_code()
    {
        await CreateAsync("dup@example.com", AppRoles.Viewer);
        var ex = await Should.ThrowAsync<BusinessException>(() => CreateAsync("DUP@example.com", AppRoles.Viewer));
        ex.Code.ShouldBe(AdminUserErrorCodes.DuplicateEmail);
        ex.Data["field"].ShouldBe("email");
    }

    [Theory]
    [InlineData("", "Aa1!Zq8#wLpX2mNv", "Viewer", "email")]
    [InlineData("not-an-email", "Aa1!Zq8#wLpX2mNv", "Viewer", "email")]
    [InlineData("ok@example.com", "short", "Viewer", "password")]
    [InlineData("ok@example.com", "Aa1!Zq8#wLpX2mNv", "Hacker", "roles")]
    public async Task Create_validates_each_field(string email, string password, string role, string member)
    {
        var ex = await Should.ThrowAsync<AbpValidationException>(() => AsAdminAsync(() =>
            Users.CreateAsync(new CreateAdminUserInput { Email = email, Password = password, Roles = new() { role } })));
        ex.ValidationErrors.SelectMany(v => v.MemberNames).ShouldContain(member);
    }

    [Fact]
    public async Task Create_requires_at_least_one_role()
    {
        var ex = await Should.ThrowAsync<AbpValidationException>(() => AsAdminAsync(() =>
            Users.CreateAsync(new CreateAdminUserInput { Email = "r@example.com", Password = GoodPassword, Roles = new() })));
        ex.ValidationErrors.SelectMany(v => v.MemberNames).ShouldContain("roles");
    }

    [Fact]
    public async Task Deactivating_the_last_super_admin_is_rejected_even_on_yourself()
    {
        var sa = await CreateAsync("only.sa@example.com", AppRoles.SuperAdmin);
        await MakeSoleSuperAdminAsync(sa.Id);

        var ex = await Should.ThrowAsync<BusinessException>(() => AsAdminAsync(() => Users.DeactivateAsync(sa.Id)));
        ex.Code.ShouldBe(AdminUserErrorCodes.LastSuperAdmin);
        (await AsAdminAsync(() => Users.GetAsync(sa.Id))).IsActive.ShouldBeTrue();
    }

    [Fact]
    public async Task Removing_the_super_admin_role_from_the_last_one_is_rejected_and_leaves_roles_unchanged()
    {
        var sa = await CreateAsync("only.sa2@example.com", AppRoles.SuperAdmin);
        await MakeSoleSuperAdminAsync(sa.Id);

        var ex = await Should.ThrowAsync<BusinessException>(() => AsAdminAsync(() =>
            Users.ReplaceRolesAsync(sa.Id, new ReplaceAdminUserRolesInput { Roles = new() { AppRoles.Viewer } })));
        ex.Code.ShouldBe(AdminUserErrorCodes.LastSuperAdmin);
        (await AsAdminAsync(() => Users.GetAsync(sa.Id))).Roles.ShouldBe(new[] { AppRoles.SuperAdmin });
        (await AuditEntriesAsync(sa.Id.ToString(), "AdminUser")).Count.ShouldBe(1); // chỉ audit lúc tạo
    }

    [Fact]
    public async Task With_a_second_active_super_admin_the_first_can_be_deactivated_and_audit_records_the_change()
    {
        var a = await CreateAsync("sa.a@example.com", AppRoles.SuperAdmin);
        var b = await CreateAsync("sa.b@example.com", AppRoles.SuperAdmin);
        await WithDbAsync(async db =>
        {
            var roleId = await db.Roles.Where(r => r.Name == AppRoles.SuperAdmin).Select(r => r.Id).SingleAsync();
            foreach (var u in await db.Users.Where(u => u.Id != a.Id && u.Id != b.Id && u.Roles.Any(r => r.RoleId == roleId)).ToListAsync())
            {
                u.SetIsActive(false);
            }

            await db.SaveChangesAsync();
            return 0;
        });

        var result = await AsAdminAsync(() => Users.DeactivateAsync(a.Id));
        result.IsActive.ShouldBeFalse();

        var last = (await AuditEntriesAsync(a.Id.ToString(), "AdminUser")).Last();
        last.Action.ShouldBe(AuditActions.ChangeStatus);
        last.Changes.ShouldContain("isActive");

        // b giờ là SuperAdmin cuối cùng
        await Should.ThrowAsync<BusinessException>(() => AsAdminAsync(() => Users.DeactivateAsync(b.Id)));
    }

    [Fact]
    public async Task Deactivation_revokes_every_session_of_the_user()
    {
        var viewer = await CreateAsync("revoke@example.com", AppRoles.Viewer);
        await WithDbAsync(async db =>
        {
            db.AdminSessions.Add(new AdminSession(Guid.NewGuid(), SessionToken.Hash(SessionToken.Generate()), viewer.Id, DateTime.UtcNow));
            await db.SaveChangesAsync();
            return 0;
        });

        await AsAdminAsync(() => Users.DeactivateAsync(viewer.Id));

        var sessions = await WithDbAsync(db => db.AdminSessions.AsNoTracking().Where(s => s.UserId == viewer.Id).ToListAsync());
        sessions.ShouldNotBeEmpty();
        sessions.ShouldAllBe(s => s.RevokedAt != null);
    }

    [Fact]
    public async Task Replacing_roles_audits_before_and_after_and_clears_scope_when_sales_staff_is_removed()
    {
        var user = await CreateAsync("sales@example.com", AppRoles.SalesStaff);
        var hours = new[] { "monday", "tuesday", "wednesday", "thursday", "friday", "saturday", "sunday" }
            .Select(d => new DayHoursDto { Day = d, Open = "08:00", Close = "17:00" }).ToList();
        var showroomId = (await AsAdminAsync(() => GetRequiredService<IShowroomAppService>().CreateAsync(new SaveShowroomInput
        {
            Name = "Showroom scope", Address = "Địa chỉ", Province = "Hà Nội", Phone = "0912345678", OpeningHours = hours,
        }))).Id;
        await AsAdminAsync(() => GetRequiredService<IAdminUserShowroomAppService>()
            .ReplaceAsync(user.Id, new ReplaceUserShowroomsInput { ShowroomIds = new() { showroomId } }));
        var updated = await AsAdminAsync(() =>
            Users.ReplaceRolesAsync(user.Id, new ReplaceAdminUserRolesInput { Roles = new() { AppRoles.Viewer } }));
        updated.Roles.ShouldBe(new[] { AppRoles.Viewer });
        (await WithDbAsync(db => db.UserShowrooms.CountAsync(x => x.UserId == user.Id))).ShouldBe(0);

        var last = (await AuditEntriesAsync(user.Id.ToString(), "AdminUser")).Last();
        last.Changes.ShouldContain("SalesStaff");
        last.Changes.ShouldContain("Viewer");
        last.Changes.ShouldContain(showroomId.ToString());
    }

    [Fact]
    public async Task List_filters_by_keyword_role_and_active_and_pages()
    {
        await CreateAsync("alpha@example.com", AppRoles.Viewer);
        var beta = await CreateAsync("beta@example.com", AppRoles.ContentEditor);
        await AsAdminAsync(() => Users.DeactivateAsync(beta.Id));

        (await AsAdminAsync(() => Users.GetListAsync(new AdminUserListInput { Keyword = "ALPHA" }))).Items.Select(i => i.Email)
            .ShouldBe(new[] { "alpha@example.com" });
        (await AsAdminAsync(() => Users.GetListAsync(new AdminUserListInput { Role = AppRoles.ContentEditor }))).Items.Count.ShouldBe(1);
        (await AsAdminAsync(() => Users.GetListAsync(new AdminUserListInput { IsActive = false }))).Items.Select(i => i.Id)
            .ShouldBe(new[] { beta.Id });
        (await AsAdminAsync(() => Users.GetListAsync(new AdminUserListInput { PageSize = 1 }))).Items.Count.ShouldBe(1);
        await Should.ThrowAsync<AbpValidationException>(() => AsAdminAsync(() => Users.GetListAsync(new AdminUserListInput { PageSize = 101 })));
    }

    [Fact]
    public async Task Update_changes_email_and_rejects_stale_concurrency_stamp_and_unknown_user()
    {
        var u = await CreateAsync("old@example.com", AppRoles.Viewer);
        var updated = await AsAdminAsync(() => Users.UpdateAsync(u.Id, new UpdateAdminUserInput { Email = "new@example.com", ConcurrencyStamp = u.ConcurrencyStamp }));
        updated.Email.ShouldBe("new@example.com");

        await Should.ThrowAsync<AbpDbConcurrencyException>(() => AsAdminAsync(() =>
            Users.UpdateAsync(u.Id, new UpdateAdminUserInput { Email = "newer@example.com", ConcurrencyStamp = u.ConcurrencyStamp })));
        await Should.ThrowAsync<EntityNotFoundException>(() => AsAdminAsync(() => Users.GetAsync(Guid.NewGuid())));
    }
}