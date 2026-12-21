using System;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using CarDealership.CoreService.Identity;
using CarDealership.CoreService.Identity.Permissions;
using Microsoft.AspNetCore.Authorization;
using Shouldly;
using Volo.Abp.Validation;
using Xunit;

namespace CarDealership.CoreService.Audit;

/// <summary>Task 6.22 (Req 17.6–17.8, 15.12): truy vấn Audit_Log chỉ đọc, ma trận Role × Permission.</summary>
[Collection(CoreServiceTestConsts.CollectionDefinitionName)]
[Trait("Category", "Integration")]
public class AuditQueryTests : AdminTestBase
{
    private IAuditQueryAppService Query => GetRequiredService<IAuditQueryAppService>();
    private IAuditTrail Trail => GetRequiredService<IAuditTrail>();

    private Task WriteAsync(string action, string type, string id, string value) =>
        AsAdminAsync(() => Trail.WriteAsync(action, type, id, null, new System.Collections.Generic.Dictionary<string, object?> { ["name"] = value }));

    [Fact]
    public async Task Entries_are_sorted_by_time_descending_with_default_page_size_50()
    {
        for (var i = 0; i < 3; i++)
        {
            await WriteAsync(AuditActions.Create, "Brand", $"b{i}", $"v{i}");
            await Task.Delay(5);
        }

        var page = await AsAdminAsync(() => Query.GetListAsync(new AuditQueryInput()));
        page.TotalCount.ShouldBe(3L);
        page.Items.Select(i => i.EntityId).ShouldBe(new[] { "b2", "b1", "b0" });
        new AuditQueryInput().PageSize.ShouldBe(50);
        page.Items[0].Changes.Single().Field.ShouldBe("name");
    }

    [Fact]
    public async Task Filters_combine_with_AND()
    {
        await WriteAsync(AuditActions.Create, "Brand", "b1", "x");
        await WriteAsync(AuditActions.Update, "Brand", "b1", "y");
        await WriteAsync(AuditActions.Create, "CarModel", "m1", "z");

        async Task<int> CountAsync(AuditQueryInput i) => (int)(await AsAdminAsync(() => Query.GetListAsync(i))).TotalCount;

        (await CountAsync(new AuditQueryInput { EntityType = "Brand" })).ShouldBe(2);
        (await CountAsync(new AuditQueryInput { EntityType = "Brand", Action = AuditActions.Update })).ShouldBe(1);
        (await CountAsync(new AuditQueryInput { EntityType = "Brand", EntityId = "b1", Action = AuditActions.Create })).ShouldBe(1);
        (await CountAsync(new AuditQueryInput { ActorId = ActorId })).ShouldBe(3);
        (await CountAsync(new AuditQueryInput { ActorId = Guid.NewGuid() })).ShouldBe(0);
        (await CountAsync(new AuditQueryInput { EntityType = "CarModel", Action = AuditActions.Update })).ShouldBe(0);
    }

    [Fact]
    public async Task Time_range_is_inclusive_on_both_ends()
    {
        await WriteAsync(AuditActions.Create, "Brand", "b1", "x");
        var entry = (await AuditEntriesAsync("b1")).Single();

        async Task<int> CountAsync(DateTime? from, DateTime? to) =>
            (int)(await AsAdminAsync(() => Query.GetListAsync(new AuditQueryInput { From = from, To = to }))).TotalCount;

        (await CountAsync(entry.OccurredAt, entry.OccurredAt)).ShouldBe(1);
        (await CountAsync(entry.OccurredAt.AddTicks(10), null)).ShouldBe(0);
        (await CountAsync(null, entry.OccurredAt.AddTicks(-10))).ShouldBe(0);
        (await CountAsync(entry.OccurredAt.AddHours(-1), entry.OccurredAt.AddHours(1))).ShouldBe(1);
    }

    [Fact]
    public async Task Invalid_paging_or_reversed_range_is_a_400_per_field()
    {
        var now = DateTime.UtcNow;
        foreach (var input in new[]
                 {
                     new AuditQueryInput { PageSize = 101 }, new AuditQueryInput { PageSize = 0 },
                     new AuditQueryInput { Page = 0 }, new AuditQueryInput { From = now, To = now.AddDays(-1) },
                 })
        {
            await Should.ThrowAsync<AbpValidationException>(() => AsAdminAsync(() => Query.GetListAsync(input)));
        }

        (await AsAdminAsync(() => Query.GetListAsync(new AuditQueryInput { PageSize = 100 }))).Items.Count.ShouldBe(0);
    }

    [Fact]
    public async Task Sensitive_fields_have_only_a_name_in_the_result()
    {
        await AsAdminAsync(() => Trail.WriteAsync(AuditActions.Create, "AdminUser", "u1", null,
            new System.Collections.Generic.Dictionary<string, object?> { ["password"] = "S3cret!value", ["email"] = "a@b.c" }));
        var item = (await AsAdminAsync(() => Query.GetListAsync(new AuditQueryInput { EntityType = "AdminUser" }))).Items.Single();
        var password = item.Changes.Single(c => c.Field == "password");
        password.Sensitive.ShouldBeTrue();
        password.After.ShouldBeNull();
    }

    [Fact]
    public void Query_service_is_read_only_and_requires_AuditLog_View()
    {
        typeof(AuditQueryAppService).GetCustomAttribute<AuthorizeAttribute>()!.Policy.ShouldBe(AppPermissions.AuditLogView);
        typeof(IAuditQueryAppService).GetMethods().Select(m => m.Name).ShouldBe(new[] { nameof(IAuditQueryAppService.GetListAsync) });
    }

    [Fact]
    public async Task Role_matrix_is_4_by_9_and_only_SalesStaff_leads_cells_carry_a_scope()
    {
        var matrix = await AsAdminAsync(() => GetRequiredService<IRoleMatrixAppService>().GetAsync());
        matrix.Permissions.ShouldBe(AppPermissions.All);
        matrix.Rows.Select(r => r.Role).ShouldBe(AppRoles.All);
        matrix.Rows.ShouldAllBe(r => r.Cells.Count == 9);
        matrix.Rows.Single(r => r.Role == AppRoles.SuperAdmin).Cells.ShouldAllBe(c => c.Granted && c.Scope == null);
        var sales = matrix.Rows.Single(r => r.Role == AppRoles.SalesStaff).Cells;
        sales.Where(c => c.Granted).Select(c => c.Permission).ShouldBe(new[] { AppPermissions.LeadsView, AppPermissions.LeadsManage });
        sales.Where(c => c.Granted).ShouldAllBe(c => c.Scope == "Showroom_Scope");
        matrix.Rows.Single(r => r.Role == AppRoles.Viewer).Cells.Single(c => c.Granted).Permission.ShouldBe(AppPermissions.AnalyticsView);
        typeof(IRoleMatrixAppService).GetMethods().Select(m => m.Name).ShouldBe(new[] { nameof(IRoleMatrixAppService.GetAsync) });
        typeof(RoleMatrixAppService).GetCustomAttribute<AuthorizeAttribute>()!.Policy.ShouldBe(AppPermissions.UsersManage);
    }
}