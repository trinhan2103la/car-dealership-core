using System;
using System.Linq;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Validation;
using Xunit;

namespace CarDealership.CoreService.Leads;

/// <summary>Task 7.1, 7.6, 7.8 (Req 5.8, 12.1–12.5, 13.1–13.8): entity Lead, bảng chuyển trạng thái, guard lái thử.</summary>
public class LeadTests
{
    private static readonly DateTime Now = new(2026, 12, 1, 3, 0, 0, DateTimeKind.Utc); // 10:00 GMT+7, thứ Ba

    private static LeadInput Consult(string? email = null, string name = "Nguyễn An", string phone = "0912 345 678") =>
        new(LeadType.Consultation, name, phone, email, null, null, null, null);

    private static Lead NewLead(LeadType type = LeadType.Consultation, bool spam = false)
    {
        var input = type switch
        {
            LeadType.TestDrive => new LeadInput(type, "Trần Bình", "0912345678", null, null, Guid.NewGuid(), Guid.NewGuid(), Now.AddDays(3)),
            LeadType.ShowroomContact => new LeadInput(type, "Trần Bình", "0912345678", null, "Cần hỏi về giờ mở cửa", null, Guid.NewGuid(), null),
            _ => Consult(),
        };
        return Lead.Create(Guid.NewGuid(), "LD-2612-ABC234", input, "+84912345678", Now, spam);
    }

    private static readonly OpeningWindow[] Hours = Enum.GetValues<DayOfWeek>()
        .Select(d => d == DayOfWeek.Sunday
            ? new OpeningWindow(d, true, null, null)
            : new OpeningWindow(d, false, new TimeOnly(8, 0), new TimeOnly(17, 30)))
        .ToArray();

    [Fact]
    public void Initial_status_is_New_for_consultation_and_contact_and_Registered_for_test_drive()
    {
        NewLead(LeadType.Consultation).Status.ShouldBe(LeadStatus.New);
        NewLead(LeadType.ShowroomContact).Status.ShouldBe(LeadStatus.New);
        var td = NewLead(LeadType.TestDrive);
        td.Status.ShouldBe(LeadStatus.Registered);
        td.RegisteredAt.ShouldBe(Now);
        td.PreferredAt.ShouldNotBeNull();
        NewLead().RegisteredAt.ShouldBeNull();
    }

    [Fact]
    public void Honeypot_lead_is_saved_as_Spam_with_consent_recorded()
    {
        var lead = NewLead(spam: true);
        lead.Status.ShouldBe(LeadStatus.Spam);
        lead.ConsentAt.ShouldBe(Now);
        lead.ConsentVersion.ShouldBe(LeadConsts.CurrentConsentVersion);
    }

    [Theory]
    [InlineData("A", false)]
    [InlineData("An", true)]
    [InlineData("   An   ", true)]
    public void Full_name_is_2_to_100_chars_after_trim(string name, bool ok) =>
        Lead.Validate(Consult(name: name), out _).Any.ShouldBe(!ok);

    [Fact]
    public void Full_name_100_ok_101_rejected()
    {
        Lead.Validate(Consult(name: new string('a', 100)), out _).Any.ShouldBeFalse();
        Lead.Validate(Consult(name: new string('a', 101)), out _).Members.ShouldContain("fullName");
    }

    [Theory]
    [InlineData("0912345678", true)]
    [InlineData("84912345678", true)]
    [InlineData("+84 912.345-678", true)]
    [InlineData("091234567", false)]
    [InlineData("abc", false)]
    public void Phone_is_normalized_or_rejected(string phone, bool ok)
    {
        var errors = Lead.Validate(Consult(phone: phone), out var normalized);
        errors.Any.ShouldBe(!ok);
        if (ok)
        {
            normalized.ShouldBe("+84912345678");
        }
    }

    [Fact]
    public void Email_254_ok_255_rejected_and_format_checked()
    {
        var local = new string('a', 242);
        Lead.Validate(Consult(email: $"{local}@example.com"), out _).Any.ShouldBeFalse(); // 242 + 12 = 254
        Lead.Validate(Consult(email: $"{local}a@example.com"), out _).Members.ShouldContain("email");
        Lead.Validate(Consult(email: "không-phải-email"), out _).Members.ShouldContain("email");
    }

    [Fact]
    public void Showroom_contact_needs_showroom_and_message_10_to_1000()
    {
        var bad = new LeadInput(LeadType.ShowroomContact, "An Bình", "0912345678", null, "ngắn", null, null, null);
        Lead.Validate(bad, out _).Members.ShouldBe(new[] { "message", "showroomId" }, ignoreOrder: true);
        var ok = bad with { Message = new string('x', 10), ShowroomId = Guid.NewGuid() };
        Lead.Validate(ok, out _).Any.ShouldBeFalse();
        Lead.Validate(ok with { Message = new string('x', 1001) }, out _).Members.ShouldContain("message");
    }

    [Fact]
    public void Test_drive_needs_model_showroom_and_time()
    {
        var bad = new LeadInput(LeadType.TestDrive, "An Bình", "0912345678", null, null, null, null, null);
        Lead.Validate(bad, out _).Members.ShouldBe(new[] { "carModelId", "showroomId", "preferredAt" }, ignoreOrder: true);
    }

    // ---------------------------------------------------------------- Lead (Consultation/ShowroomContact)

    [Fact]
    public void Closing_needs_a_reason_of_5_to_500_chars_after_trim_and_returns_the_trimmed_reason()
    {
        foreach (var bad in new[] { null, "", "    ", " abcd ", new string('x', 501) })
        {
            var lead = NewLead();
            Should.Throw<AbpValidationException>(() => lead.ChangeStatus(LeadStatus.Closed, bad));
            lead.Status.ShouldBe(LeadStatus.New);
        }

        var ok = NewLead();
        ok.ChangeStatus(LeadStatus.Closed, "  hết nhu cầu  ").ShouldBe("hết nhu cầu");
        ok.Status.ShouldBe(LeadStatus.Closed);
        NewLead().ChangeStatus(LeadStatus.Spam, new string('x', 500)).ShouldBe(new string('x', 500));
    }

    [Fact]
    public void Contacting_does_not_need_a_reason_and_drops_any_text()
    {
        var lead = NewLead();
        lead.ChangeStatus(LeadStatus.Contacted, "bỏ qua").ShouldBeNull();
        lead.Status.ShouldBe(LeadStatus.Contacted);
    }

    [Fact]
    public void Terminal_and_self_transitions_are_422_with_allowed_targets()
    {
        var lead = NewLead();
        var self = Should.Throw<BusinessException>(() => lead.ChangeStatus(LeadStatus.New, null));
        self.Code.ShouldBe(LeadErrorCodes.InvalidTransition);
        ((string[])self.Data["allowedTargets"]!).ShouldBe(new[] { "Contacted", "Closed", "Spam" });

        lead.ChangeStatus(LeadStatus.Closed, "đã xử lý xong");
        Should.Throw<BusinessException>(() => lead.ChangeStatus(LeadStatus.Contacted, null)).Code.ShouldBe(LeadErrorCodes.InvalidTransition);
        lead.Status.ShouldBe(LeadStatus.Closed);
    }

    [Fact]
    public void Status_machine_has_exactly_5_transitions()
    {
        LeadStateMachine.AllowedTransitionCount.ShouldBe(5);
        TestDriveStateMachine.AllowedTransitionCount.ShouldBe(4);
        LeadStateMachine.IsTerminal(LeadStatus.Closed).ShouldBeTrue();
        LeadStateMachine.IsTerminal(LeadStatus.Spam).ShouldBeTrue();
        TestDriveStateMachine.IsTerminal(LeadStatus.Completed).ShouldBeTrue();
        TestDriveStateMachine.IsTerminal(LeadStatus.Cancelled).ShouldBeTrue();
    }

    [Fact]
    public void Test_drive_cannot_use_the_lead_status_machine_and_vice_versa()
    {
        Should.Throw<BusinessException>(() => NewLead(LeadType.TestDrive).ChangeStatus(LeadStatus.Closed, "đóng lịch lái thử"));
        Should.Throw<BusinessException>(() => NewLead().Confirm(Now.AddDays(1), Now, Hours));
    }

    // ---------------------------------------------------------------- Test_Drive

    private static DateTime At(int day, int hour, int minute = 0) => new DateTime(2026, 12, day, hour, minute, 0, DateTimeKind.Utc).AddHours(-7);

    [Fact]
    public void Confirm_requires_future_slot_inside_opening_hours_inclusive_of_both_edges()
    {
        // 2026-12-02 là thứ Tư; giờ mở 08:00–17:30 GMT+7.
        foreach (var (h, m) in new[] { (8, 0), (17, 30), (12, 15) })
        {
            var lead = NewLead(LeadType.TestDrive);
            lead.Confirm(At(2, h, m), Now, Hours);
            lead.Status.ShouldBe(LeadStatus.Confirmed);
            lead.ConfirmedSlotAt.ShouldBe(At(2, h, m));
            lead.ConfirmedAt.ShouldBe(Now);
        }

        foreach (var (h, m) in new[] { (7, 59), (17, 31), (0, 0) })
        {
            var lead = NewLead(LeadType.TestDrive);
            var ex = Should.Throw<BusinessException>(() => lead.Confirm(At(2, h, m), Now, Hours));
            ex.Data["field"].ShouldBe("confirmedSlotAt");
            lead.Status.ShouldBe(LeadStatus.Registered);
            lead.ConfirmedAt.ShouldBeNull();
            lead.ConfirmedSlotAt.ShouldBeNull();
        }
    }

    [Fact]
    public void Confirm_rejects_missing_past_and_closed_day_slots()
    {
        var lead = NewLead(LeadType.TestDrive);
        Should.Throw<BusinessException>(() => lead.Confirm(null, Now, Hours)).Code.ShouldBe(LeadErrorCodes.TestDriveRule);
        Should.Throw<BusinessException>(() => lead.Confirm(Now.AddMinutes(-1), Now, Hours));
        Should.Throw<BusinessException>(() => lead.Confirm(Now, Now, Hours)); // đúng bằng hiện tại không phải "sau"
        Should.Throw<BusinessException>(() => lead.Confirm(At(6, 10), Now, Hours)); // Chủ nhật đóng cửa
        lead.Status.ShouldBe(LeadStatus.Registered);
    }

    [Fact]
    public void Complete_is_refused_before_the_confirmed_slot_and_allowed_from_it()
    {
        var lead = NewLead(LeadType.TestDrive);
        lead.Confirm(At(2, 10), Now, Hours);
        var slot = At(2, 10);
        Should.Throw<BusinessException>(() => lead.Complete(slot.AddSeconds(-1))).Data["field"].ShouldBe("status");
        lead.Status.ShouldBe(LeadStatus.Confirmed);
        lead.CompletedAt.ShouldBeNull();
        lead.Complete(slot);
        lead.Status.ShouldBe(LeadStatus.Completed);
        lead.CompletedAt.ShouldBe(slot);
    }

    [Fact]
    public void Cancel_needs_reason_1_to_500_and_a_source()
    {
        foreach (var (reason, source) in new (string?, CancelSource?)[] { (null, CancelSource.Customer), ("  ", CancelSource.Customer), (new string('x', 501), CancelSource.Showroom), ("lý do", null), ("lý do", (CancelSource)99) })
        {
            var lead = NewLead(LeadType.TestDrive);
            Should.Throw<BusinessException>(() => lead.Cancel(reason, source, Now)).Code.ShouldBe(LeadErrorCodes.TestDriveRule);
            lead.Status.ShouldBe(LeadStatus.Registered);
            lead.CancelledAt.ShouldBeNull();
            lead.CancelSource.ShouldBeNull();
        }

        var ok = NewLead(LeadType.TestDrive);
        ok.Cancel(" khách bận ", CancelSource.Customer, Now).ShouldBe("khách bận");
        ok.Status.ShouldBe(LeadStatus.Cancelled);
        ok.CancelSource.ShouldBe(CancelSource.Customer);
        ok.CancelledAt.ShouldBe(Now);
        NewLead(LeadType.TestDrive).Cancel("x", CancelSource.Showroom, Now).ShouldBe("x");
        NewLead(LeadType.TestDrive).Cancel(new string('x', 500), CancelSource.Showroom, Now).Length.ShouldBe(500);
    }

    [Fact]
    public void Test_drive_transitions_outside_the_table_are_422_and_leave_timestamps_untouched()
    {
        var lead = NewLead(LeadType.TestDrive);
        Should.Throw<BusinessException>(() => lead.Complete(Now)).Code.ShouldBe(LeadErrorCodes.InvalidTransition); // Registered→Completed
        lead.Confirm(At(2, 10), Now, Hours);
        var confirmedAt = lead.ConfirmedAt;
        Should.Throw<BusinessException>(() => lead.Confirm(At(2, 11), Now.AddHours(1), Hours)).Code.ShouldBe(LeadErrorCodes.InvalidTransition); // tự chuyển
        lead.ConfirmedAt.ShouldBe(confirmedAt);
        lead.ConfirmedSlotAt.ShouldBe(At(2, 10));
        lead.Cancel("hủy", CancelSource.Showroom, Now.AddHours(2));
        var cancelledAt = lead.CancelledAt;
        foreach (var act in new Action[]
                 {
                     () => lead.Confirm(At(2, 12), Now, Hours),
                     () => lead.Complete(At(2, 12)),
                     () => lead.Cancel("lại", CancelSource.Customer, Now.AddDays(1)),
                 })
        {
            Should.Throw<BusinessException>(act).Code.ShouldBe(LeadErrorCodes.InvalidTransition);
        }

        lead.CancelledAt.ShouldBe(cancelledAt);
        lead.Status.ShouldBe(LeadStatus.Cancelled);
    }

    [Fact]
    public void LeadHistory_requires_utc_and_keeps_note_for_notes_and_transitions()
    {
        Should.Throw<ArgumentException>(() => LeadHistory.NoteAdded(Guid.NewGuid(), Guid.NewGuid(), null, "x", DateTime.Now));
        var h = LeadHistory.Transition(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), LeadStatus.New, LeadStatus.Closed, "đã xong", Now);
        h.FromStatus.ShouldBe(LeadStatus.New);
        h.ToStatus.ShouldBe(LeadStatus.Closed);
        h.Note.ShouldBe("đã xong");
        LeadHistory.NoteAdded(Guid.NewGuid(), Guid.NewGuid(), null, "ghi chú", Now).ToStatus.ShouldBeNull();
    }
}