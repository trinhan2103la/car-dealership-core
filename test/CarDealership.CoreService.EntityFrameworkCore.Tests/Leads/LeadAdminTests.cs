using System;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using CarDealership.CoreService.Identity.Permissions;
using Microsoft.AspNetCore.Authorization;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Data;
using Volo.Abp.Validation;
using Xunit;
namespace CarDealership.CoreService.Leads;
/// <summary>Task 7.6, 7.7 (Req 12.1–12.7): đổi trạng thái Consultation/ShowroomContact, ghi chú, lịch sử, Audit_Log, 409/422.</summary>
[Collection(CoreServiceTestConsts.CollectionDefinitionName)]
[Trait("Category", "Integration")]
public class LeadAdminTests : LeadTestBase
{
    private async Task<Guid> NewConsultationAsync(string phone = "0912345678") =>
        await LeadIdAsync((await SubmitAsync(Consultation(phone))).ReferenceCode);
    [Fact]
    public void Manage_needs_Leads_Manage_and_reads_need_Leads_View()
    {
        typeof(LeadAdminAppService).GetCustomAttribute<AuthorizeAttribute>()!.Policy.ShouldBe(AppPermissions.LeadsManage);
        typeof(TestDriveAdminAppService).GetCustomAttribute<AuthorizeAttribute>()!.Policy.ShouldBe(AppPermissions.LeadsManage);
        typeof(LeadQueryAppService).GetCustomAttribute<AuthorizeAttribute>()!.Policy.ShouldBe(AppPermissions.LeadsView);
        typeof(LeadSubmissionAppService).GetCustomAttribute<AuthorizeAttribute>().ShouldBeNull();
    }
    [Fact]
    public async Task New_to_Contacted_writes_one_history_row_and_one_audit_entry()
    {
        var id = await NewConsultationAsync();
        TestClock.Advance(TimeSpan.FromMinutes(5));
        var detail = await AsAdminAsync(() => LeadAdmin.ChangeStatusAsync(id, new ChangeLeadStatusInput { To = LeadStatus.Contacted }));
        detail.Status.ShouldBe(LeadStatus.Contacted);
        detail.AllowedTargets.ShouldBe(new[] { LeadStatus.Closed, LeadStatus.Spam }, ignoreOrder: true);
        var history = await HistoryAsync(id);
        history.Count.ShouldBe(1);
        history[0].FromStatus.ShouldBe(LeadStatus.New);
        history[0].ToStatus.ShouldBe(LeadStatus.Contacted);
        history[0].ActorId.ShouldBe(ActorId);
        history[0].CreatedAt.ShouldBe(T0.AddMinutes(5));
        history[0].Note.ShouldBeNull();
        detail.History.Count.ShouldBe(1);
        var audit = await AuditEntriesAsync(id.ToString(), LeadConsts.EntityType);
        audit.Count.ShouldBe(1);
        audit[0].Action.ShouldBe("ChangeStatus");
        audit[0].Changes.ShouldContain("Contacted");
    }
    [Theory]
    [InlineData(LeadStatus.Closed)]
    [InlineData(LeadStatus.Spam)]
    public async Task Closed_and_Spam_need_a_5_to_500_char_reason_kept_in_history(LeadStatus target)
    {
        var id = await NewConsultationAsync();
        foreach (var bad in new[] { null, "", "   ", "abcd", new string('x', 501) })
        {
            var ex = await Should.ThrowAsync<AbpValidationException>(() =>
                AsAdminAsync(() => LeadAdmin.ChangeStatusAsync(id, new ChangeLeadStatusInput { To = target, Reason = bad })));
            ex.ValidationErrors.SelectMany(e => e.MemberNames).ShouldBe(new[] { "reason" });
        }
        (await LeadAsync(id)).Status.ShouldBe(LeadStatus.New);
        (await HistoryAsync(id)).ShouldBeEmpty();
        await AsAdminAsync(() => LeadAdmin.ChangeStatusAsync(id, new ChangeLeadStatusInput { To = target, Reason = "  Khách đã mua xe  " }));
        (await HistoryAsync(id)).Single().Note.ShouldBe("Khách đã mua xe");
        (await LeadAsync(id)).Status.ShouldBe(target);
    }
    [Fact]
    public async Task Transitions_outside_the_table_are_422_and_change_nothing()
    {
        var id = await NewConsultationAsync();
        foreach (var to in new[] { LeadStatus.New, LeadStatus.Registered, LeadStatus.Confirmed, LeadStatus.Completed, LeadStatus.Cancelled })
        {
            var ex = await Should.ThrowAsync<BusinessException>(() =>
                AsAdminAsync(() => LeadAdmin.ChangeStatusAsync(id, new ChangeLeadStatusInput { To = to })));
            ex.Code.ShouldBe(LeadErrorCodes.InvalidTransition);
            ex.Data["currentState"].ShouldBe("New");
        }
        await AsAdminAsync(() => LeadAdmin.ChangeStatusAsync(id, new ChangeLeadStatusInput { To = LeadStatus.Closed, Reason = "Đã xong việc" }));
        // Closed là trạng thái kết thúc.
        foreach (var to in Enum.GetValues<LeadStatus>())
        {
            var ex = await Should.ThrowAsync<BusinessException>(() =>
                AsAdminAsync(() => LeadAdmin.ChangeStatusAsync(id, new ChangeLeadStatusInput { To = to, Reason = "Đổi lại lần nữa" })));
            ((string[])ex.Data["allowedTargets"]!).ShouldBeEmpty();
        }
        (await HistoryAsync(id)).Count.ShouldBe(1);
        (await AuditEntriesAsync(id.ToString(), LeadConsts.EntityType)).Count.ShouldBe(1);
    }
    [Fact]
    public async Task Test_drive_leads_cannot_use_the_consultation_state_machine()
    {
        var model = await CreatePublishedModelAsync();
        var showroom = await CreateShowroomAsync();
        var id = await LeadIdAsync((await SubmitAsync(TestDrive(model, showroom, T0.AddHours(30)))).ReferenceCode);
        var ex = await Should.ThrowAsync<BusinessException>(() =>
            AsAdminAsync(() => LeadAdmin.ChangeStatusAsync(id, new ChangeLeadStatusInput { To = LeadStatus.Contacted })));
        ex.Code.ShouldBe(LeadErrorCodes.InvalidTransition);
        (await LeadAsync(id)).Status.ShouldBe(LeadStatus.Registered);
    }
    [Fact]
    public async Task Stale_concurrency_stamp_is_409_and_keeps_the_first_change()
    {
        var id = await NewConsultationAsync();
        var stamp = (await AsAdminAsync(() => Query.GetAsync(id))).ConcurrencyStamp;
        await AsAdminAsync(() => LeadAdmin.ChangeStatusAsync(id, new ChangeLeadStatusInput { To = LeadStatus.Contacted, ConcurrencyStamp = stamp }));
        await Should.ThrowAsync<AbpDbConcurrencyException>(() =>
            AsAdminAsync(() => LeadAdmin.ChangeStatusAsync(id, new ChangeLeadStatusInput { To = LeadStatus.Spam, Reason = "Số máy ảo", ConcurrencyStamp = stamp })));
        (await LeadAsync(id)).Status.ShouldBe(LeadStatus.Contacted);
        (await HistoryAsync(id)).Count.ShouldBe(1);
    }
    [Fact]
    public async Task Audit_failure_rolls_back_the_status_change_and_its_history()
    {
        var id = await NewConsultationAsync();
        FaultSwitch.FailWrites = true;
        try
        {
            await Should.ThrowAsync<Exception>(() =>
                AsAdminAsync(() => LeadAdmin.ChangeStatusAsync(id, new ChangeLeadStatusInput { To = LeadStatus.Contacted })));
        }
        finally
        {
            FaultSwitch.FailWrites = false;
        }
        (await LeadAsync(id)).Status.ShouldBe(LeadStatus.New);
        (await HistoryAsync(id)).ShouldBeEmpty();
    }
    [Fact]
    public async Task Notes_are_trimmed_1_to_2000_chars_appended_without_changing_status()
    {
        var id = await NewConsultationAsync();
        foreach (var bad in new[] { null, "", "   ", new string('x', 2001) })
        {
            var ex = await Should.ThrowAsync<AbpValidationException>(() => AsAdminAsync(() => LeadAdmin.AddNoteAsync(id, new AddLeadNoteInput { Note = bad })));
            ex.ValidationErrors.SelectMany(e => e.MemberNames).ShouldBe(new[] { "note" });
        }
        await AsAdminAsync(() => LeadAdmin.AddNoteAsync(id, new AddLeadNoteInput { Note = "  Gọi lại lúc 15h  " }));
        TestClock.Advance(TimeSpan.FromMinutes(1));
        var detail = await AsAdminAsync(() => LeadAdmin.AddNoteAsync(id, new AddLeadNoteInput { Note = new string('y', 2000) }));
        detail.Status.ShouldBe(LeadStatus.New);
        detail.History.Select(h => h.Note).ShouldBe(new[] { "Gọi lại lúc 15h", new string('y', 2000) });
        detail.History.ShouldAllBe(h => h.FromStatus == null && h.ToStatus == null && h.ActorId == ActorId);
        var audit = await AuditEntriesAsync(id.ToString(), LeadConsts.EntityType);
        audit.Count.ShouldBe(2);
        // Audit không chứa nội dung ghi chú (có thể có thông tin cá nhân).
        audit.ShouldAllBe(a => !a.Changes.Contains("15h"));
    }
    [Fact]
    public async Task Unknown_lead_is_404_for_every_operation()
    {
        var missing = Guid.NewGuid();
        await Should.ThrowAsync<Volo.Abp.Domain.Entities.EntityNotFoundException>(() => AsAdminAsync(() => Query.GetAsync(missing)));
        await Should.ThrowAsync<Volo.Abp.Domain.Entities.EntityNotFoundException>(() =>
            AsAdminAsync(() => LeadAdmin.ChangeStatusAsync(missing, new ChangeLeadStatusInput { To = LeadStatus.Contacted })));
        await Should.ThrowAsync<Volo.Abp.Domain.Entities.EntityNotFoundException>(() =>
            AsAdminAsync(() => LeadAdmin.AddNoteAsync(missing, new AddLeadNoteInput { Note = "x" })));
        await Should.ThrowAsync<Volo.Abp.Domain.Entities.EntityNotFoundException>(() =>
            AsAdminAsync(() => TestDriveAdmin.TransitionAsync(missing, new TestDriveTransitionInput { To = LeadStatus.Confirmed })));
    }
}
