using System;
using System.Linq;
using System.Threading.Tasks;
using Shouldly;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Validation;
using Xunit;
namespace CarDealership.CoreService.Leads;
/// <summary>Task 7.8–7.11, 7.17 (Req 12.8–12.13, 13.10, 13.11): danh sách, bộ lọc, che dữ liệu, chi tiết, Showroom_Scope.</summary>
[Collection(CoreServiceTestConsts.CollectionDefinitionName)]
[Trait("Category", "Integration")]
public class LeadQueryTests : LeadTestBase
{
    private async Task<Guid> ContactAsync(Guid showroomId, string phone)
    {
        var r = await SubmitAsync(new SubmitLeadInput
        {
            Type = LeadType.ShowroomContact, FullName = "Lê Chi", Phone = phone, Message = "Cho tôi hỏi giờ mở cửa", ShowroomId = showroomId, Consent = true,
        });
        return await LeadIdAsync(r.ReferenceCode);
    }
    [Fact]
    public async Task List_is_newest_first_masked_and_full_detail_shows_contact()
    {
        await SubmitAsync(new SubmitLeadInput { Type = LeadType.Consultation, FullName = "Nguyễn An", Phone = "0912345678", Email = "an@example.com", Consent = true });
        TestClock.Advance(TimeSpan.FromMinutes(1));
        await SubmitAsync(Consultation("0987654321"));
        var page = await AsAdminAsync(() => Query.GetListAsync(new LeadListInput()));
        page.TotalCount.ShouldBe(2);
        page.Items[0].PhoneMasked.ShouldBe("09xx xxx 321");
        page.Items[1].PhoneMasked.ShouldBe("09xx xxx 678");
        page.Items[1].EmailMasked.ShouldBe("a***@example.com");
        var detail = await AsAdminAsync(() => Query.GetAsync(page.Items[1].Id));
        detail.Phone.ShouldBe("+84912345678");
        detail.Email.ShouldBe("an@example.com");
        detail.ConsentVersion.ShouldBe(LeadConsts.CurrentConsentVersion);
        detail.AllowedTargets.ShouldBe(new[] { LeadStatus.Contacted, LeadStatus.Closed, LeadStatus.Spam }, ignoreOrder: true);
    }
    [Fact]
    public async Task Filters_combine_with_AND_and_date_bounds_are_inclusive()
    {
        var model = await CreatePublishedModelAsync();
        var showroom = await CreateShowroomAsync();
        var a = await LeadIdAsync((await SubmitAsync(Consultation("0911111111", model))).ReferenceCode);
        TestClock.Advance(TimeSpan.FromHours(1));
        var b = await LeadIdAsync((await SubmitAsync(Consultation("0922222222"))).ReferenceCode);
        TestClock.Advance(TimeSpan.FromHours(1));
        var c = await ContactAsync(showroom, "0933333333");
        await AsAdminAsync(() => LeadAdmin.ChangeStatusAsync(b, new ChangeLeadStatusInput { To = LeadStatus.Contacted }));
        async Task<Guid[]> Ids(LeadListInput input) => (await AsAdminAsync(() => Query.GetListAsync(input))).Items.Select(i => i.Id).ToArray();
        (await Ids(new LeadListInput { Type = LeadType.Consultation })).ShouldBe(new[] { b, a });
        (await Ids(new LeadListInput { Type = LeadType.Consultation, Status = LeadStatus.New })).ShouldBe(new[] { a });
        (await Ids(new LeadListInput { CarModelId = model })).ShouldBe(new[] { a });
        (await Ids(new LeadListInput { ShowroomId = showroom })).ShouldBe(new[] { c });
        (await Ids(new LeadListInput { ShowroomId = showroom, Type = LeadType.Consultation })).ShouldBeEmpty();
        (await Ids(new LeadListInput { From = T0.AddHours(1), To = T0.AddHours(1) })).ShouldBe(new[] { b });
        (await Ids(new LeadListInput { From = T0, To = T0.AddHours(1) })).ShouldBe(new[] { b, a });
        (await Ids(new LeadListInput { IsPossibleDuplicate = true })).ShouldBeEmpty();
    }
    [Fact]
    public async Task Paging_is_capped_at_50_and_bad_ranges_are_400()
    {
        for (var i = 0; i < 52; i++)
        {
            await SubmitAsync(Consultation($"09{i:D8}"));
            TestClock.Advance(TimeSpan.FromSeconds(1));
        }
        var first = await AsAdminAsync(() => Query.GetListAsync(new LeadListInput()));
        first.TotalCount.ShouldBe(52);
        first.Items.Count.ShouldBe(50);
        (await AsAdminAsync(() => Query.GetListAsync(new LeadListInput { Page = 2 }))).Items.Count.ShouldBe(2);
        foreach (var bad in new[]
                 {
                     new LeadListInput { PageSize = 51 }, new LeadListInput { PageSize = 0 }, new LeadListInput { Page = 0 },
                     new LeadListInput { From = T0.AddDays(1), To = T0 },
                 })
        {
            await Should.ThrowAsync<AbpValidationException>(() => AsAdminAsync(() => Query.GetListAsync(bad)));
        }
    }
    [Fact]
    public async Task Duplicate_detail_lists_related_leads_both_ways()
    {
        var first = await LeadIdAsync((await SubmitAsync(Consultation())).ReferenceCode);
        TestClock.Advance(TimeSpan.FromHours(2));
        var second = await LeadIdAsync((await SubmitAsync(Consultation())).ReferenceCode);
        var dup = await AsAdminAsync(() => Query.GetAsync(second));
        dup.IsPossibleDuplicate.ShouldBeTrue();
        dup.DuplicateOfId.ShouldBe(first);
        dup.Related.Select(r => r.Id).ShouldBe(new[] { first });
        (await AsAdminAsync(() => Query.GetAsync(first))).Related.Select(r => r.Id).ShouldBe(new[] { second });
        (await AsAdminAsync(() => Query.GetListAsync(new LeadListInput { IsPossibleDuplicate = true }))).Items.Single().Id.ShouldBe(second);
    }
    [Fact]
    public async Task Test_drive_list_filters_on_the_slot_and_orders_by_it()
    {
        var model = await CreatePublishedModelAsync();
        var showroom = await CreateShowroomAsync();
        var late = await LeadIdAsync((await SubmitAsync(TestDrive(model, showroom, T0.AddDays(3), "0911111111"))).ReferenceCode);
        var early = await LeadIdAsync((await SubmitAsync(TestDrive(model, showroom, T0.AddHours(30), "0922222222"))).ReferenceCode);
        await SubmitAsync(Consultation("0933333333"));
        // Xác nhận "late" sớm hơn: lọc theo giờ đã xác nhận, không theo giờ mong muốn.
        await AsAdminAsync(() => TestDriveAdmin.TransitionAsync(late, new TestDriveTransitionInput { To = LeadStatus.Confirmed, ConfirmedSlotAt = new DateTimeOffset(T0.AddHours(26)) }));
        var all = await AsAdminAsync(() => Query.GetTestDriveListAsync(new TestDriveListInput()));
        all.Items.Select(i => i.Id).ShouldBe(new[] { early, late });
        (await AsAdminAsync(() => Query.GetTestDriveListAsync(new TestDriveListInput { From = T0.AddHours(26), To = T0.AddHours(26) })))
            .Items.Select(i => i.Id).ShouldBe(new[] { late });
        (await AsAdminAsync(() => Query.GetTestDriveListAsync(new TestDriveListInput { Status = LeadStatus.Registered })))
            .Items.Select(i => i.Id).ShouldBe(new[] { early });
    }
    [Fact]
    public async Task Scoped_staff_sees_only_their_showrooms_and_unassigned_leads_and_gets_404_elsewhere()
    {
        var mine = await CreateShowroomAsync();
        var other = await CreateShowroomAsync();
        var inScope = await ContactAsync(mine, "0911111111");
        var outOfScope = await ContactAsync(other, "0922222222");
        var unassigned = await LeadIdAsync((await SubmitAsync(Consultation("0933333333"))).ReferenceCode);
        var staff = await CreateScopedStaffAsync(mine);
        var visible = await AsUserAsync(staff, () => Query.GetListAsync(new LeadListInput()));
        visible.Items.Select(i => i.Id).ShouldBe(new[] { inScope, unassigned }, ignoreOrder: true);
        (await AsUserAsync(staff, () => Query.GetListAsync(new LeadListInput { ShowroomId = other }))).Items.ShouldBeEmpty();
        (await AsUserAsync(staff, () => Query.GetAsync(inScope))).Phone.ShouldBe("+84911111111");
        var notFound = await Should.ThrowAsync<EntityNotFoundException>(() => AsUserAsync(staff, () => Query.GetAsync(outOfScope)));
        var missing = await Should.ThrowAsync<EntityNotFoundException>(() => AsUserAsync(staff, () => Query.GetAsync(Guid.NewGuid())));
        notFound.EntityType.ShouldBe(missing.EntityType);
        await Should.ThrowAsync<EntityNotFoundException>(() =>
            AsUserAsync(staff, () => LeadAdmin.ChangeStatusAsync(outOfScope, new ChangeLeadStatusInput { To = LeadStatus.Contacted })));
        await Should.ThrowAsync<EntityNotFoundException>(() =>
            AsUserAsync(staff, () => LeadAdmin.AddNoteAsync(outOfScope, new AddLeadNoteInput { Note = "x" })));
        (await LeadAsync(outOfScope)).Status.ShouldBe(LeadStatus.New);
        (await HistoryAsync(outOfScope)).ShouldBeEmpty();
        // Admin không có scope thấy tất cả.
        (await AsAdminAsync(() => Query.GetListAsync(new LeadListInput()))).TotalCount.ShouldBe(3);
    }
    [Fact]
    public async Task Scoped_staff_cannot_see_or_move_test_drives_of_other_showrooms()
    {
        var model = await CreatePublishedModelAsync();
        var mine = await CreateShowroomAsync();
        var other = await CreateShowroomAsync();
        var a = await LeadIdAsync((await SubmitAsync(TestDrive(model, mine, T0.AddHours(30), "0911111111"))).ReferenceCode);
        var b = await LeadIdAsync((await SubmitAsync(TestDrive(model, other, T0.AddHours(30), "0922222222"))).ReferenceCode);
        var staff = await CreateScopedStaffAsync(mine);
        (await AsUserAsync(staff, () => Query.GetTestDriveListAsync(new TestDriveListInput()))).Items.Select(i => i.Id).ShouldBe(new[] { a });
        await Should.ThrowAsync<EntityNotFoundException>(() => AsUserAsync(staff, () =>
            TestDriveAdmin.TransitionAsync(b, new TestDriveTransitionInput { To = LeadStatus.Cancelled, Reason = "x", CancelSource = CancelSource.Customer })));
        (await LeadAsync(b)).Status.ShouldBe(LeadStatus.Registered);
    }
    [Fact]
    public async Task Related_leads_outside_scope_are_hidden()
    {
        var mine = await CreateShowroomAsync();
        var other = await CreateShowroomAsync();
        var first = await ContactAsync(other, "0911111111");
        TestClock.Advance(TimeSpan.FromHours(1));
        var second = await ContactAsync(mine, "0911111111");
        (await AsAdminAsync(() => Query.GetAsync(second))).Related.Select(r => r.Id).ShouldBe(new[] { first });
        var staff = await CreateScopedStaffAsync(mine);
        var seen = await AsUserAsync(staff, () => Query.GetAsync(second));
        seen.IsPossibleDuplicate.ShouldBeTrue();
        seen.Related.ShouldBeEmpty();
    }
}
