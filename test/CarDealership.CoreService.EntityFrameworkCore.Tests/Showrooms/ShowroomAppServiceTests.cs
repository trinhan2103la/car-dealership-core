using System;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Threading.Tasks;
using CarDealership.CoreService.Audit;
using CarDealership.CoreService.Identity.Permissions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Data;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Validation;
using Xunit;

namespace CarDealership.CoreService.Showrooms;

/// <summary>
/// Task 4.5, 4.7 (Req 11.1, 11.3, 11.4, 11.7, 11.9, 17): Showroom trên PostgreSQL thật, UoW có transaction: 400 theo trường
/// (từng ngày giờ mở cửa), 409 trùng tên (kể cả khác hoa thường và đồng thời), ConcurrencyStamp, 422 chặn Inactive, đúng một
/// Audit_Log mỗi thay đổi, rollback khi audit lỗi. (403 kiểm ở HttpApi.Tests với pipeline thật.)
/// </summary>
[Collection(CoreServiceTestConsts.CollectionDefinitionName)]
[Trait("Category", "Integration")]
public class ShowroomAppServiceTests : AdminTestBase
{
    private IShowroomAppService Showrooms => GetRequiredService<IShowroomAppService>();

    private static readonly string[] Days = { "monday", "tuesday", "wednesday", "thursday", "friday", "saturday", "sunday" };

    private static SaveShowroomInput Input(
        string name = "Showroom Cầu Giấy", string phone = "0912 345 678", string? email = "caugiay@example.com",
        Action<System.Collections.Generic.List<DayHoursDto>>? hours = null)
    {
        var list = Days.Select(d => new DayHoursDto { Day = d, Closed = false, Open = "08:00", Close = "17:30" }).ToList();
        hours?.Invoke(list);
        return new SaveShowroomInput
        {
            Name = name,
            Address = "123 Xuân Thủy, Cầu Giấy",
            Province = "Hà Nội",
            Phone = phone,
            Email = email,
            OpeningHours = list,
            Latitude = 21.036m,
            Longitude = 105.783m,
        };
    }

    private Task<ShowroomDto> CreateAsync(string name = "Showroom Cầu Giấy") =>
        AsAdminAsync(() => Showrooms.CreateAsync(Input(name)));

    private static string[] Members(AbpValidationException ex) =>
        ex.ValidationErrors.SelectMany(e => e.MemberNames).OrderBy(m => m, StringComparer.Ordinal).ToArray();

    [Fact]
    public async Task Create_stores_trimmed_normalized_showroom_as_active_with_seven_days()
    {
        var created = await AsAdminAsync(() => Showrooms.CreateAsync(Input(name: "  Showroom Cầu Giấy  ")));

        created.Name.ShouldBe("Showroom Cầu Giấy");
        created.Phone.ShouldBe("+84912345678");
        created.Status.ShouldBe(ShowroomStatus.Active);
        created.OpeningHours.Select(d => d.Day).ShouldBe(Days);
        created.ConcurrencyStamp.ShouldNotBeNullOrEmpty();
        created.CreationTime.Kind.ShouldBe(DateTimeKind.Utc);

        var loaded = await AsAdminAsync(() => Showrooms.GetAsync(created.Id));
        loaded.OpeningHours.ShouldAllBe(d => d.Open == "08:00" && d.Close == "17:30" && !d.Closed);
    }

    [Fact]
    public async Task Closed_day_roundtrips_through_jsonb()
    {
        var created = await AsAdminAsync(() => Showrooms.CreateAsync(Input(hours: h =>
            h[6] = new DayHoursDto { Day = "sunday", Closed = true })));

        var loaded = await AsAdminAsync(() => Showrooms.GetAsync(created.Id));

        var sunday = loaded.OpeningHours.Single(d => d.Day == "sunday");
        sunday.Closed.ShouldBeTrue();
        sunday.Open.ShouldBeNull();
        sunday.Close.ShouldBeNull();
    }

    [Fact]
    public async Task Invalid_input_returns_every_field_and_each_bad_day_in_one_response()
    {
        var input = Input(name: "  ", phone: "123", email: "nope", hours: h =>
        {
            h[1] = new DayHoursDto { Day = "tuesday", Closed = false, Open = "09:00", Close = "09:00" };
            h.RemoveAt(4);
        });

        var ex = await Should.ThrowAsync<AbpValidationException>(() => AsAdminAsync(() => Showrooms.CreateAsync(input)));

        Members(ex).ShouldBe(new[] { "email", "name", "openingHours.friday", "openingHours.tuesday", "phone" });
        (await WithDbAsync(db => db.Showrooms.CountAsync())).ShouldBe(0);
        (await AuditEntriesAsync()).ShouldBeEmpty();
    }

    [Fact]
    public async Task Duplicate_name_is_409_even_when_case_and_spaces_differ()
    {
        await CreateAsync("Showroom Cầu Giấy");

        var ex = await Should.ThrowAsync<BusinessException>(() => CreateAsync("  SHOWROOM CẦU GIẤY "));

        ex.Code.ShouldBe(ShowroomErrorCodes.Duplicate);
        ex.Data["field"].ShouldBe("name");
        (await WithDbAsync(db => db.Showrooms.CountAsync())).ShouldBe(1);
        (await AuditEntriesAsync(entityType: ShowroomConsts.EntityType)).Count.ShouldBe(1);
    }

    [Fact]
    public async Task Concurrent_creates_with_the_same_name_leave_exactly_one_showroom()
    {
        var results = await Task.WhenAll(
            Enumerable.Range(0, 4).Select(_ => CreateAsync("Cùng một tên").ContinueWith(t => t.Exception?.GetBaseException())));

        results.Count(e => e is null).ShouldBe(1);
        results.Where(e => e is not null).ShouldAllBe(e => e is BusinessException && ((BusinessException)e).Code == ShowroomErrorCodes.Duplicate);
        (await WithDbAsync(db => db.Showrooms.CountAsync())).ShouldBe(1);
    }

    [Fact]
    public async Task Create_writes_exactly_one_audit_entry_with_before_empty()
    {
        var created = await CreateAsync();

        var entries = await AuditEntriesAsync(created.Id.ToString());
        entries.Count.ShouldBe(1);
        entries[0].Action.ShouldBe(AuditActions.Create);
        entries[0].EntityType.ShouldBe(ShowroomConsts.EntityType);
        entries[0].ActorId.ShouldBe(ActorId);
        entries[0].CorrelationId.ShouldBe("test-cid");
        var fields = JsonDocument.Parse(entries[0].Changes).RootElement.EnumerateArray().Select(c => c.GetProperty("field").GetString()).ToList();
        fields.ShouldContain("name");
        fields.ShouldContain("phone");
        fields.ShouldContain("openingHours");
    }

    [Fact]
    public async Task Update_persists_changes_and_audits_only_the_changed_fields()
    {
        var created = await CreateAsync();

        var updated = await AsAdminAsync(() => Showrooms.UpdateAsync(created.Id, Input(phone: "0868 123 456", hours: h =>
            h[0] = new DayHoursDto { Day = "monday", Closed = false, Open = "07:30", Close = "18:00" })));

        updated.Phone.ShouldBe("+84868123456");
        updated.OpeningHours[0].Open.ShouldBe("07:30");
        var entry = (await AuditEntriesAsync(created.Id.ToString())).Last();
        entry.Action.ShouldBe(AuditActions.Update);
        JsonDocument.Parse(entry.Changes).RootElement.EnumerateArray().Select(c => c.GetProperty("field").GetString())
            .OrderBy(f => f).ShouldBe(new[] { "openingHours", "phone" });
    }

    [Fact]
    public async Task Update_without_any_change_writes_no_audit()
    {
        var created = await CreateAsync();

        await AsAdminAsync(() => Showrooms.UpdateAsync(created.Id, Input()));

        (await AuditEntriesAsync(created.Id.ToString())).Count.ShouldBe(1);
    }

    [Fact]
    public async Task Update_with_invalid_hours_is_400_and_keeps_stored_data()
    {
        var created = await CreateAsync();

        var ex = await Should.ThrowAsync<AbpValidationException>(() => AsAdminAsync(() => Showrooms.UpdateAsync(created.Id, Input(
            name: "Tên mới", hours: h => h[2] = new DayHoursDto { Day = "wednesday", Closed = false, Open = "20:00", Close = "08:00" }))));

        Members(ex).ShouldBe(new[] { "openingHours.wednesday" });
        var stored = await AsAdminAsync(() => Showrooms.GetAsync(created.Id));
        stored.Name.ShouldBe("Showroom Cầu Giấy");
        stored.ConcurrencyStamp.ShouldBe(created.ConcurrencyStamp);
    }

    [Fact]
    public async Task Rename_onto_another_showroom_name_is_409()
    {
        await CreateAsync("A");
        var b = await CreateAsync("B");

        var ex = await Should.ThrowAsync<BusinessException>(() => AsAdminAsync(() => Showrooms.UpdateAsync(b.Id, Input(name: "a"))));

        ex.Code.ShouldBe(ShowroomErrorCodes.Duplicate);
        (await AsAdminAsync(() => Showrooms.GetAsync(b.Id))).Name.ShouldBe("B");
    }

    [Fact]
    public async Task Stale_concurrency_stamp_is_409_and_current_stamp_is_accepted()
    {
        var created = await CreateAsync();
        var first = Input(name: "Lần một");
        first.ConcurrencyStamp = created.ConcurrencyStamp;
        var afterFirst = await AsAdminAsync(() => Showrooms.UpdateAsync(created.Id, first));

        var stale = Input(name: "Lần hai");
        stale.ConcurrencyStamp = created.ConcurrencyStamp;
        await Should.ThrowAsync<AbpDbConcurrencyException>(() => AsAdminAsync(() => Showrooms.UpdateAsync(created.Id, stale)));

        var fresh = Input(name: "Lần hai");
        fresh.ConcurrencyStamp = afterFirst.ConcurrencyStamp;
        (await AsAdminAsync(() => Showrooms.UpdateAsync(created.Id, fresh))).Name.ShouldBe("Lần hai");
    }

    [Fact]
    public async Task Missing_showroom_is_404()
    {
        await Should.ThrowAsync<EntityNotFoundException>(() => AsAdminAsync(() => Showrooms.GetAsync(Guid.NewGuid())));
        await Should.ThrowAsync<EntityNotFoundException>(() => AsAdminAsync(() => Showrooms.UpdateAsync(Guid.NewGuid(), Input())));
    }

    [Fact]
    public async Task Inactive_is_allowed_without_upcoming_test_drives_and_audited()
    {
        var created = await CreateAsync();

        var result = await AsAdminAsync(() => Showrooms.ChangeStatusAsync(created.Id, new ChangeShowroomStatusInput { Status = ShowroomStatus.Inactive }));

        result.Status.ShouldBe(ShowroomStatus.Inactive);
        var entry = (await AuditEntriesAsync(created.Id.ToString())).Last();
        entry.Action.ShouldBe(AuditActions.ChangeStatus);
        JsonDocument.Parse(entry.Changes).RootElement.EnumerateArray().Single().GetProperty("field").GetString().ShouldBe("status");
    }

    [Fact]
    public async Task Upcoming_test_drives_keep_showroom_active_with_422_count_and_no_audit()
    {
        var created = await CreateAsync();
        UpcomingTestDrives.Count = 3;

        var ex = await Should.ThrowAsync<BusinessException>(() => AsAdminAsync(() =>
            Showrooms.ChangeStatusAsync(created.Id, new ChangeShowroomStatusInput { Status = ShowroomStatus.Inactive })));

        ex.Code.ShouldBe(ShowroomErrorCodes.HasUpcomingTestDrives);
        ex.Data["upcomingTestDriveCount"].ShouldBe(3);
        (await AsAdminAsync(() => Showrooms.GetAsync(created.Id))).Status.ShouldBe(ShowroomStatus.Active);
        (await AuditEntriesAsync(created.Id.ToString())).Count.ShouldBe(1);
    }

    [Fact]
    public async Task Reactivating_an_inactive_showroom_ignores_the_counter()
    {
        var created = await CreateAsync();
        await AsAdminAsync(() => Showrooms.ChangeStatusAsync(created.Id, new ChangeShowroomStatusInput { Status = ShowroomStatus.Inactive }));
        UpcomingTestDrives.Count = 9;

        var result = await AsAdminAsync(() => Showrooms.ChangeStatusAsync(created.Id, new ChangeShowroomStatusInput { Status = ShowroomStatus.Active }));

        result.Status.ShouldBe(ShowroomStatus.Active);
    }

    [Fact]
    public async Task Audit_failure_rolls_the_showroom_back()
    {
        FaultSwitch.FailWrites = true;

        await Should.ThrowAsync<InvalidOperationException>(() => CreateAsync());

        (await WithDbAsync(db => db.Showrooms.CountAsync())).ShouldBe(0);
    }

    [Fact]
    public async Task List_filters_by_status_province_and_keyword_without_diacritics_and_pages()
    {
        var a = await AsAdminAsync(() => Showrooms.CreateAsync(Input(name: "Showroom Cầu Giấy")));
        var b = await AsAdminAsync(() =>
        {
            var input = Input(name: "Showroom Quận 1");
            input.Province = "TP. Hồ Chí Minh";
            input.Address = "1 Nguyễn Huệ, Quận 1";
            return Showrooms.CreateAsync(input);
        });
        await AsAdminAsync(() => Showrooms.ChangeStatusAsync(b.Id, new ChangeShowroomStatusInput { Status = ShowroomStatus.Inactive }));

        (await AsAdminAsync(() => Showrooms.GetListAsync(new ShowroomListInput { Keyword = "cau giay" }))).Items.Select(s => s.Id).ShouldBe(new[] { a.Id });
        (await AsAdminAsync(() => Showrooms.GetListAsync(new ShowroomListInput { Status = ShowroomStatus.Inactive }))).Items.Select(s => s.Id).ShouldBe(new[] { b.Id });
        (await AsAdminAsync(() => Showrooms.GetListAsync(new ShowroomListInput { Province = "ho chi minh" }))).TotalCount.ShouldBe(0);
        (await AsAdminAsync(() => Showrooms.GetListAsync(new ShowroomListInput { Province = "tp. ho chi minh" }))).TotalCount.ShouldBe(1);

        var page = await AsAdminAsync(() => Showrooms.GetListAsync(new ShowroomListInput { Page = 2, PageSize = 1 }));
        page.TotalCount.ShouldBe(2);
        page.Items.Count.ShouldBe(1);
    }

    [Fact]
    public async Task List_rejects_invalid_paging_per_parameter()
    {
        var ex = await Should.ThrowAsync<AbpValidationException>(() =>
            AsAdminAsync(() => Showrooms.GetListAsync(new ShowroomListInput { Page = 0, PageSize = 101 })));

        Members(ex).ShouldBe(new[] { "page", "pageSize" });
    }

    [Fact]
    public async Task Public_list_returns_only_active_showrooms_without_internal_fields()
    {
        var active = await CreateAsync("Đang mở");
        var inactive = await CreateAsync("Đã đóng");
        await AsAdminAsync(() => Showrooms.ChangeStatusAsync(inactive.Id, new ChangeShowroomStatusInput { Status = ShowroomStatus.Inactive }));

        var list = await GetRequiredService<IPublicShowroomAppService>().GetListAsync(new PublicShowroomListInput());

        list.Select(s => s.Id).ShouldBe(new[] { active.Id });
        typeof(PublicShowroomDto).GetProperties().Select(p => p.Name)
            .Intersect(new[] { "ConcurrencyStamp", "Status", "IsDemo", "CreationTime" }).ShouldBeEmpty();
    }

    [Fact]
    public async Task Lookup_exposes_showroom_and_scope_without_entities()
    {
        var created = await CreateAsync();
        var lookup = GetRequiredService<IShowroomLookup>();

        var item = await lookup.FindAsync(created.Id);

        item.ShouldNotBeNull();
        item!.IsActive.ShouldBeTrue();
        item.OpeningHours.Count.ShouldBe(7);
        (await lookup.FindAsync(Guid.NewGuid())).ShouldBeNull();
        (await lookup.GetActiveAsync()).Select(s => s.Id).ShouldBe(new[] { created.Id });
        (await lookup.GetScopeAsync(Guid.NewGuid())).ShouldBeEmpty();
    }

    [Fact]
    public void Writes_require_showrooms_manage_and_the_service_has_no_class_level_gate()
    {
        var type = typeof(ShowroomAppService);

        foreach (var name in new[] { nameof(ShowroomAppService.CreateAsync), nameof(ShowroomAppService.UpdateAsync), nameof(ShowroomAppService.ChangeStatusAsync) })
        {
            var attribute = type.GetMethod(name)!.GetCustomAttribute<AuthorizeAttribute>();
            attribute.ShouldNotBeNull(name);
            attribute!.Policy.ShouldBe(AppPermissions.ShowroomsManage);
        }

        // Đọc cho phép Showrooms.Manage HOẶC Leads.View: kiểm trong code (IsGranted), không gắn một [Authorize] cố định.
        type.GetCustomAttribute<AuthorizeAttribute>().ShouldBeNull();
        type.GetMethod(nameof(ShowroomAppService.GetListAsync))!.GetCustomAttribute<AuthorizeAttribute>().ShouldBeNull();
        type.GetMethod(nameof(ShowroomAppService.GetAsync))!.GetCustomAttribute<AuthorizeAttribute>().ShouldBeNull();
    }
}