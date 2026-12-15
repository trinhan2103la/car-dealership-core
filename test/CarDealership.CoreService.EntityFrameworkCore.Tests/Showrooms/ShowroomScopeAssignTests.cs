using System;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Threading.Tasks;
using CarDealership.CoreService.Audit;
using CarDealership.CoreService.Identity;
using CarDealership.CoreService.Identity.Permissions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Validation;
using Xunit;

namespace CarDealership.CoreService.Showrooms;

/// <summary>
/// Task 4.8 (Req 11.5, 11.6, 11.9): Showroom_Scope thay THẾ toàn bộ trong một transaction; từ chối gán cho user không phải
/// SalesStaff, tập rỗng, Showroom không tồn tại (và giữ nguyên scope hiện tại); audit trên Admin_User.
/// </summary>
[Collection(CoreServiceTestConsts.CollectionDefinitionName)]
[Trait("Category", "Integration")]
public class ShowroomScopeAssignTests : AdminTestBase
{
    private IAdminUserShowroomAppService Scopes => GetRequiredService<IAdminUserShowroomAppService>();

    private IShowroomAppService Showrooms => GetRequiredService<IShowroomAppService>();

    private async Task<Guid> CreateShowroomAsync(string name)
    {
        var hours = new[] { "monday", "tuesday", "wednesday", "thursday", "friday", "saturday", "sunday" }
            .Select(d => new DayHoursDto { Day = d, Open = "08:00", Close = "17:00" }).ToList();
        return (await AsAdminAsync(() => Showrooms.CreateAsync(new SaveShowroomInput
        {
            Name = name, Address = "Địa chỉ", Province = "Hà Nội", Phone = "0912345678", OpeningHours = hours,
        }))).Id;
    }

    private Task<UserShowroomsDto> ReplaceAsync(Guid userId, params Guid[] ids) =>
        AsAdminAsync(() => Scopes.ReplaceAsync(userId, new ReplaceUserShowroomsInput { ShowroomIds = ids.ToList() }));

    private Task<int> RowCountAsync() => WithDbAsync(db => db.UserShowrooms.CountAsync());

    [Fact]
    public async Task Assigning_replaces_the_whole_scope_and_takes_effect_for_the_next_request()
    {
        var user = await CreateUserAsync(AppRoles.SalesStaff);
        var a = await CreateShowroomAsync("A");
        var b = await CreateShowroomAsync("B");
        var c = await CreateShowroomAsync("C");

        (await ReplaceAsync(user, a, b)).ShowroomIds.OrderBy(i => i).ShouldBe(new[] { a, b }.OrderBy(i => i));
        var second = await ReplaceAsync(user, b, c);

        second.ShowroomIds.OrderBy(i => i).ShouldBe(new[] { b, c }.OrderBy(i => i));
        (await AsAdminAsync(() => Scopes.GetAsync(user))).ShowroomIds.OrderBy(i => i).ShouldBe(new[] { b, c }.OrderBy(i => i));
        (await GetRequiredService<IShowroomLookup>().GetScopeAsync(user)).OrderBy(i => i).ShouldBe(new[] { b, c }.OrderBy(i => i));
        (await RowCountAsync()).ShouldBe(2);
    }

    [Fact]
    public async Task Scopes_of_different_users_are_independent()
    {
        var u1 = await CreateUserAsync(AppRoles.SalesStaff);
        var u2 = await CreateUserAsync(AppRoles.SalesStaff);
        var a = await CreateShowroomAsync("A");
        var b = await CreateShowroomAsync("B");

        await ReplaceAsync(u1, a);
        await ReplaceAsync(u2, b);
        await ReplaceAsync(u1, b);

        (await AsAdminAsync(() => Scopes.GetAsync(u2))).ShowroomIds.ShouldBe(new[] { b });
        (await RowCountAsync()).ShouldBe(2);
    }

    [Fact]
    public async Task Duplicate_ids_in_the_request_are_collapsed()
    {
        var user = await CreateUserAsync(AppRoles.SalesStaff);
        var a = await CreateShowroomAsync("A");

        (await ReplaceAsync(user, a, a, a)).ShowroomIds.ShouldBe(new[] { a });
    }

    [Theory]
    [InlineData(AppRoles.Viewer)]
    [InlineData(AppRoles.ContentEditor)]
    [InlineData(AppRoles.SuperAdmin)]
    public async Task Non_sales_staff_is_rejected_with_422_and_scope_stays_empty(string role)
    {
        var user = await CreateUserAsync(role);
        var a = await CreateShowroomAsync("A");

        var ex = await Should.ThrowAsync<BusinessException>(() => ReplaceAsync(user, a));

        ex.Code.ShouldBe(ShowroomErrorCodes.ScopeUserNotSalesStaff);
        (await RowCountAsync()).ShouldBe(0);
        (await AuditEntriesAsync(entityType: ShowroomConsts.ScopeAuditEntityType)).ShouldBeEmpty();
    }

    [Fact]
    public async Task User_without_any_role_is_rejected()
    {
        var user = await CreateUserAsync();
        var a = await CreateShowroomAsync("A");

        (await Should.ThrowAsync<BusinessException>(() => ReplaceAsync(user, a))).Code.ShouldBe(ShowroomErrorCodes.ScopeUserNotSalesStaff);
    }

    [Fact]
    public async Task Empty_set_is_rejected_and_the_current_scope_is_kept()
    {
        var user = await CreateUserAsync(AppRoles.SalesStaff);
        var a = await CreateShowroomAsync("A");
        await ReplaceAsync(user, a);

        var ex = await Should.ThrowAsync<AbpValidationException>(() => ReplaceAsync(user));

        ex.ValidationErrors.SelectMany(e => e.MemberNames).ShouldBe(new[] { "showroomIds" });
        (await AsAdminAsync(() => Scopes.GetAsync(user))).ShowroomIds.ShouldBe(new[] { a });
    }

    [Fact]
    public async Task Null_set_is_rejected_like_empty()
    {
        var user = await CreateUserAsync(AppRoles.SalesStaff);

        await Should.ThrowAsync<AbpValidationException>(() =>
            AsAdminAsync(() => Scopes.ReplaceAsync(user, new ReplaceUserShowroomsInput { ShowroomIds = null })));
    }

    [Fact]
    public async Task Unknown_showroom_rejects_the_whole_request_and_keeps_the_current_scope()
    {
        var user = await CreateUserAsync(AppRoles.SalesStaff);
        var a = await CreateShowroomAsync("A");
        var b = await CreateShowroomAsync("B");
        await ReplaceAsync(user, a);

        var ex = await Should.ThrowAsync<AbpValidationException>(() => ReplaceAsync(user, b, Guid.NewGuid()));

        ex.ValidationErrors.SelectMany(e => e.MemberNames).ShouldBe(new[] { "showroomIds[1]" });
        (await AsAdminAsync(() => Scopes.GetAsync(user))).ShowroomIds.ShouldBe(new[] { a });
        (await RowCountAsync()).ShouldBe(1);
    }

    [Fact]
    public async Task Unknown_user_is_404()
    {
        var a = await CreateShowroomAsync("A");

        await Should.ThrowAsync<EntityNotFoundException>(() => ReplaceAsync(Guid.NewGuid(), a));
        await Should.ThrowAsync<EntityNotFoundException>(() => AsAdminAsync(() => Scopes.GetAsync(Guid.NewGuid())));
    }

    [Fact]
    public async Task Failed_audit_rolls_the_new_scope_back()
    {
        var user = await CreateUserAsync(AppRoles.SalesStaff);
        var a = await CreateShowroomAsync("A");
        var b = await CreateShowroomAsync("B");
        await ReplaceAsync(user, a);
        FaultSwitch.FailWrites = true;

        await Should.ThrowAsync<InvalidOperationException>(() => ReplaceAsync(user, b));

        (await WithDbAsync(db => db.UserShowrooms.Where(x => x.UserId == user).Select(x => x.ShowroomId).ToListAsync())).ShouldBe(new[] { a });
    }

    [Fact]
    public async Task Each_change_writes_one_audit_entry_on_the_admin_user_and_an_identical_set_writes_none()
    {
        var user = await CreateUserAsync(AppRoles.SalesStaff);
        var a = await CreateShowroomAsync("A");
        var b = await CreateShowroomAsync("B");

        await ReplaceAsync(user, a);
        await ReplaceAsync(user, a);
        await ReplaceAsync(user, a, b);

        var entries = await AuditEntriesAsync(user.ToString(), ShowroomConsts.ScopeAuditEntityType);
        entries.Count.ShouldBe(2);
        entries.ShouldAllBe(e => e.Action == AuditActions.Update);
        var last = JsonDocument.Parse(entries[1].Changes).RootElement.EnumerateArray().Single();
        last.GetProperty("field").GetString().ShouldBe("showroomIds");
        last.GetProperty("before").GetArrayLength().ShouldBe(1);
        last.GetProperty("after").GetArrayLength().ShouldBe(2);
    }

    [Fact]
    public async Task Deleting_a_showroom_removes_it_from_every_scope()
    {
        var user = await CreateUserAsync(AppRoles.SalesStaff);
        var a = await CreateShowroomAsync("A");
        await ReplaceAsync(user, a);

        await WithDbAsync(db => db.Database.ExecuteSqlRawAsync("delete from shr_showrooms"));

        (await RowCountAsync()).ShouldBe(0);
    }

    [Fact]
    public void Service_requires_users_manage()
    {
        typeof(AdminUserShowroomAppService).GetCustomAttribute<AuthorizeAttribute>()!.Policy.ShouldBe(AppPermissions.UsersManage);
    }
}