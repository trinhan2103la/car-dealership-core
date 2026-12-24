using System;
using System.Linq;
using System.Threading.Tasks;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Data;
using Xunit;
namespace CarDealership.CoreService.Leads;
/// <summary>Task 7.13–7.15 (Req 13.1–13.9): chuyển trạng thái lịch lái thử, guard thời điểm, giờ mở cửa, hủy, đồng thời.</summary>
[Collection(CoreServiceTestConsts.CollectionDefinitionName)]
[Trait("Category", "Integration")]
public class TestDriveAdminTests : LeadTestBase
{
    // T0 = thứ Ba 10:00 GMT+7. Showroom mở 08:00–17:30 giờ địa phương.
    private static readonly DateTime WedNoon = T0.AddHours(26);   // thứ Tư 12:00 GMT+7
    private static readonly DateTime WedEvening = T0.AddHours(32); // thứ Tư 18:00 GMT+7, ngoài giờ mở cửa
    private async Task<Guid> NewTestDriveAsync()
    {
        var model = await CreatePublishedModelAsync();
        var showroom = await CreateShowroomAsync();
        return await LeadIdAsync((await SubmitAsync(TestDrive(model, showroom, T0.AddHours(30)))).ReferenceCode);
    }
    private Task<LeadDetailDto> TransitionAsync(Guid id, TestDriveTransitionInput input) =>
        AsAdminAsync(() => TestDriveAdmin.TransitionAsync(id, input));
    private static TestDriveTransitionInput Confirm(DateTime slotUtc, string? stamp = null) =>
        new() { To = LeadStatus.Confirmed, ConfirmedSlotAt = new DateTimeOffset(slotUtc).ToOffset(TimeSpan.FromHours(7)), ConcurrencyStamp = stamp };
    private static async Task<BusinessException> RuleAsync(Func<Task> action, string code)
    {
        var ex = await Should.ThrowAsync<BusinessException>(action);
        ex.Code.ShouldBe(code);
        return ex;
    }
    [Fact]
    public async Task Registered_Confirmed_Completed_sets_each_timestamp_once_and_writes_history()
    {
        var id = await NewTestDriveAsync();
        TestClock.Advance(TimeSpan.FromMinutes(10));
        var confirmed = await TransitionAsync(id, Confirm(WedNoon));
        confirmed.Status.ShouldBe(LeadStatus.Confirmed);
        confirmed.ConfirmedSlotAt.ShouldBe(WedNoon);
        confirmed.ConfirmedAt.ShouldBe(T0.AddMinutes(10));
        confirmed.AllowedTargets.ShouldBe(new[] { LeadStatus.Completed, LeadStatus.Cancelled }, ignoreOrder: true);
        TestClock.Set(WedNoon.AddMinutes(30));
        var completed = await TransitionAsync(id, new TestDriveTransitionInput { To = LeadStatus.Completed });
        completed.Status.ShouldBe(LeadStatus.Completed);
        completed.CompletedAt.ShouldBe(WedNoon.AddMinutes(30));
        completed.ConfirmedAt.ShouldBe(T0.AddMinutes(10));
        completed.AllowedTargets.ShouldBeEmpty();
        var history = await HistoryAsync(id);
        history.Select(h => (h.FromStatus, h.ToStatus)).ShouldBe(new (LeadStatus?, LeadStatus?)[]
        {
            (LeadStatus.Registered, LeadStatus.Confirmed),
            (LeadStatus.Confirmed, LeadStatus.Completed),
        });
        (await AuditEntriesAsync(id.ToString(), LeadConsts.EntityType)).Count.ShouldBe(2);
    }
    [Fact]
    public async Task Confirm_rejects_missing_past_and_out_of_hours_slots_without_changes()
    {
        var id = await NewTestDriveAsync();
        await RuleAsync(() => TransitionAsync(id, new TestDriveTransitionInput { To = LeadStatus.Confirmed }), LeadErrorCodes.TestDriveRule);
        await RuleAsync(() => TransitionAsync(id, Confirm(T0)), LeadErrorCodes.TestDriveRule);
        await RuleAsync(() => TransitionAsync(id, Confirm(T0.AddMinutes(-1))), LeadErrorCodes.TestDriveRule);
        var ex = await RuleAsync(() => TransitionAsync(id, Confirm(WedEvening)), LeadErrorCodes.TestDriveRule);
        ex.Data["field"].ShouldBe("confirmedSlotAt");
        var lead = await LeadAsync(id);
        lead.Status.ShouldBe(LeadStatus.Registered);
        lead.ConfirmedAt.ShouldBeNull();
        lead.ConfirmedSlotAt.ShouldBeNull();
        (await HistoryAsync(id)).ShouldBeEmpty();
    }
    [Fact]
    public async Task Complete_is_rejected_before_the_confirmed_slot_and_from_Registered()
    {
        var id = await NewTestDriveAsync();
        await RuleAsync(() => TransitionAsync(id, new TestDriveTransitionInput { To = LeadStatus.Completed }), LeadErrorCodes.InvalidTransition);
        await TransitionAsync(id, Confirm(WedNoon));
        TestClock.Set(WedNoon.AddMinutes(-1));
        await RuleAsync(() => TransitionAsync(id, new TestDriveTransitionInput { To = LeadStatus.Completed }), LeadErrorCodes.TestDriveRule);
        TestClock.Set(WedNoon);
        (await TransitionAsync(id, new TestDriveTransitionInput { To = LeadStatus.Completed })).Status.ShouldBe(LeadStatus.Completed);
    }
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Cancel_needs_a_1_to_500_char_reason_and_a_source(bool afterConfirm)
    {
        var id = await NewTestDriveAsync();
        if (afterConfirm)
        {
            await TransitionAsync(id, Confirm(WedNoon));
        }
        foreach (var bad in new[] { null, "  ", new string('x', 501) })
        {
            await RuleAsync(() => TransitionAsync(id, new TestDriveTransitionInput { To = LeadStatus.Cancelled, Reason = bad, CancelSource = CancelSource.Customer }), LeadErrorCodes.TestDriveRule);
        }
        var noSource = await RuleAsync(() => TransitionAsync(id, new TestDriveTransitionInput { To = LeadStatus.Cancelled, Reason = "Bận" }), LeadErrorCodes.TestDriveRule);
        noSource.Data["field"].ShouldBe("cancelSource");
        TestClock.Advance(TimeSpan.FromMinutes(3));
        var done = await TransitionAsync(id, new TestDriveTransitionInput { To = LeadStatus.Cancelled, Reason = " Khách bận ", CancelSource = CancelSource.Showroom });
        done.Status.ShouldBe(LeadStatus.Cancelled);
        done.CancelSource.ShouldBe(CancelSource.Showroom);
        done.CancelledAt.ShouldBe(T0.AddMinutes(3));
        done.History.Last().Note.ShouldBe("Khách bận");
        // Cancelled là kết thúc.
        await RuleAsync(() => TransitionAsync(id, Confirm(WedNoon)), LeadErrorCodes.InvalidTransition);
    }
    [Fact]
    public async Task Consultation_leads_cannot_use_the_test_drive_state_machine()
    {
        var id = await LeadIdAsync((await SubmitAsync(Consultation())).ReferenceCode);
        await RuleAsync(() => TransitionAsync(id, Confirm(WedNoon)), LeadErrorCodes.InvalidTransition);
        (await LeadAsync(id)).Status.ShouldBe(LeadStatus.New);
    }
    [Fact]
    public async Task Twenty_concurrent_confirms_with_the_same_stamp_have_exactly_one_winner()
    {
        var id = await NewTestDriveAsync();
        var stamp = (await AsAdminAsync(() => Query.GetAsync(id))).ConcurrencyStamp;
        var attempts = Enumerable.Range(0, 20).Select(async i =>
        {
            try
            {
                await TransitionAsync(id, Confirm(WedNoon.AddMinutes(i), stamp));
                return "ok";
            }
            catch (AbpDbConcurrencyException)
            {
                return "409";
            }
        }).ToList();
        var results = await Task.WhenAll(attempts);
        results.Count(r => r == "ok").ShouldBe(1);
        results.Count(r => r == "409").ShouldBe(19);
        (await HistoryAsync(id)).Count.ShouldBe(1);
        var lead = await LeadAsync(id);
        lead.Status.ShouldBe(LeadStatus.Confirmed);
        lead.ConfirmedAt.ShouldBe(T0);
    }
    [Fact]
    public async Task Concurrent_confirm_and_cancel_without_stamp_still_leave_one_consistent_result()
    {
        var id = await NewTestDriveAsync();
        var outcomes = await Task.WhenAll(
            Run(() => TransitionAsync(id, Confirm(WedNoon))),
            Run(() => TransitionAsync(id, new TestDriveTransitionInput { To = LeadStatus.Cancelled, Reason = "Bận", CancelSource = CancelSource.Customer })));
        outcomes.Count(o => o).ShouldBeGreaterThanOrEqualTo(1);
        var lead = await LeadAsync(id);
        var history = await HistoryAsync(id);
        // Mỗi thao tác thắng đúng một dòng lịch sử; trạng thái cuối khớp dòng cuối.
        history.Count.ShouldBe(outcomes.Count(o => o));
        history.Last().ToStatus.ShouldBe(lead.Status);
        static async Task<bool> Run(Func<Task> action)
        {
            try
            {
                await action();
                return true;
            }
            catch (AbpDbConcurrencyException)
            {
                return false;
            }
            catch (BusinessException)
            {
                return false;
            }
        }
    }
}
