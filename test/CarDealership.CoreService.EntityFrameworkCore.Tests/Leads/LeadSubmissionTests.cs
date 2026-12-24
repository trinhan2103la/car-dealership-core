using System;
using System.Data;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using CarDealership.CoreService.Catalog;
using CarDealership.CoreService.Catalog.CarModels;
using CarDealership.CoreService.EntityFrameworkCore.Leads;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Shouldly;
using Volo.Abp.Validation;
using Xunit;

namespace CarDealership.CoreService.Leads;

/// <summary>Task 7.1, 7.4, 7.12 (Req 5.5–5.8, 5.10, 5.12, 5.13, 5.18): gửi Lead công khai, Possible_Duplicate, honeypot.</summary>
[Collection(CoreServiceTestConsts.CollectionDefinitionName)]
[Trait("Category", "Integration")]
public class LeadSubmissionTests : LeadTestBase
{
    private static readonly Regex CodeShape = new("^LD-2612-[A-Z2-9]{6}$");

    private async Task<string[]> FieldsOfRejectionAsync(SubmitLeadInput input)
    {
        var ex = await Should.ThrowAsync<AbpValidationException>(() => SubmitAsync(input));
        return ex.ValidationErrors.SelectMany(v => v.MemberNames).ToArray();
    }

    [Fact]
    public async Task General_consultation_is_stored_as_New_with_normalized_phone_consent_and_a_reference_code()
    {
        var result = await SubmitAsync(new SubmitLeadInput
        {
            Type = LeadType.Consultation, FullName = "  Nguyễn An  ", Phone = "091 234.5678", Email = " an@example.com ", Message = "Cần tư vấn", Consent = true,
        });

        CodeShape.IsMatch(result.ReferenceCode).ShouldBeTrue(result.ReferenceCode);
        var lead = (await AllLeadsAsync()).Single();
        lead.Status.ShouldBe(LeadStatus.New);
        lead.FullName.ShouldBe("Nguyễn An");
        lead.PhoneNormalized.ShouldBe("+84912345678");
        lead.Email.ShouldBe("an@example.com");
        lead.CarModelId.ShouldBeNull();
        lead.ConsentAt.ShouldBe(T0);
        lead.ConsentVersion.ShouldBe(LeadConsts.CurrentConsentVersion);
        lead.RegisteredAt.ShouldBeNull();
        lead.IsPossibleDuplicate.ShouldBeFalse();
    }

    [Fact]
    public async Task Every_invalid_field_is_reported_in_one_400_and_nothing_is_stored()
    {
        var fields = await FieldsOfRejectionAsync(new SubmitLeadInput { Type = LeadType.Consultation, FullName = "A", Phone = "123", Email = "x", Consent = false });
        fields.ShouldBe(new[] { "fullName", "phone", "email", "consent" }, ignoreOrder: true);
        (await AllLeadsAsync()).ShouldBeEmpty();
    }

    [Fact]
    public async Task Consultation_for_a_model_needs_it_to_be_Published()
    {
        var published = await CreatePublishedModelAsync();
        await SubmitAsync(Consultation(carModelId: published));

        var hidden = await CreatePublishedModelAsync();
        await AsAdminAsync(() => GetRequiredService<ICarModelAppService>().ChangeStatusAsync(hidden, new ChangeCatalogStatusInput { Status = CatalogStatus.Hidden }));
        (await FieldsOfRejectionAsync(Consultation(carModelId: hidden))).ShouldBe(new[] { "carModelId" });
        (await FieldsOfRejectionAsync(Consultation(carModelId: Guid.NewGuid()))).ShouldBe(new[] { "carModelId" });
        (await AllLeadsAsync()).Count.ShouldBe(1);
    }

    [Fact]
    public async Task Showroom_contact_needs_an_Active_showroom()
    {
        var active = await CreateShowroomAsync();
        var inactive = await CreateShowroomAsync(active: false);
        var ok = await SubmitAsync(new SubmitLeadInput { Type = LeadType.ShowroomContact, FullName = "An Bình", Phone = "0912345678", Message = "Cho tôi hỏi giờ mở cửa", ShowroomId = active, Consent = true });
        (await LeadAsync(await LeadIdAsync(ok.ReferenceCode))).ShowroomId.ShouldBe(active);

        (await FieldsOfRejectionAsync(new SubmitLeadInput { Type = LeadType.ShowroomContact, FullName = "An Bình", Phone = "0912345678", Message = "Cho tôi hỏi giờ mở cửa", ShowroomId = inactive, Consent = true }))
            .ShouldBe(new[] { "showroomId" });
    }

    [Fact]
    public async Task Test_drive_is_stored_as_Registered_with_registered_at_and_preferred_time()
    {
        var model = await CreatePublishedModelAsync();
        var showroom = await CreateShowroomAsync();
        var result = await SubmitAsync(TestDrive(model, showroom, T0.AddHours(30)));
        var lead = await LeadAsync(await LeadIdAsync(result.ReferenceCode));
        lead.Status.ShouldBe(LeadStatus.Registered);
        lead.RegisteredAt.ShouldBe(T0);
        lead.PreferredAt.ShouldBe(T0.AddHours(30));
    }

    [Fact]
    public async Task Test_drive_window_accepts_24_hours_and_60_days_and_rejects_one_minute_either_side()
    {
        var model = await CreatePublishedModelAsync();
        var showroom = await CreateShowroomAsync();

        // T0 = 10:00 GMT+7 nên T0+24h và T0+60d đều là 10:00, trong giờ mở cửa.
        await SubmitAsync(TestDrive(model, showroom, T0.AddHours(24), "0911111111"));
        await SubmitAsync(TestDrive(model, showroom, T0.AddDays(60), "0922222222"));
        (await FieldsOfRejectionAsync(TestDrive(model, showroom, T0.AddHours(24).AddMinutes(-1), "0933333333"))).ShouldBe(new[] { "preferredAt" });
        (await FieldsOfRejectionAsync(TestDrive(model, showroom, T0.AddDays(60).AddMinutes(1), "0944444444"))).ShouldBe(new[] { "preferredAt" });
        (await AllLeadsAsync()).Count.ShouldBe(2);
    }

    [Fact]
    public async Task Test_drive_outside_opening_hours_is_rejected_on_the_preferred_at_field()
    {
        var model = await CreatePublishedModelAsync();
        var showroom = await CreateShowroomAsync();
        // 07:59 và 17:31 GMT+7 của ngày mai+1 (giờ mở 08:00–17:30, gồm biên).
        var day = new DateTime(2026, 12, 3, 0, 0, 0, DateTimeKind.Utc);
        (await FieldsOfRejectionAsync(TestDrive(model, showroom, day.AddHours(7).AddMinutes(59).AddHours(-7)))).ShouldBe(new[] { "preferredAt" });
        (await FieldsOfRejectionAsync(TestDrive(model, showroom, day.AddHours(17).AddMinutes(31).AddHours(-7), "0922222222"))).ShouldBe(new[] { "preferredAt" });
        await SubmitAsync(TestDrive(model, showroom, day.AddHours(8).AddHours(-7), "0933333333"));
        await SubmitAsync(TestDrive(model, showroom, day.AddHours(17).AddMinutes(30).AddHours(-7), "0944444444"));
        (await AllLeadsAsync()).Count.ShouldBe(2);
    }

    [Fact]
    public async Task Test_drive_needs_inactive_model_or_showroom_reported_per_field()
    {
        var model = await CreatePublishedModelAsync();
        var inactive = await CreateShowroomAsync(active: false);
        var fields = await FieldsOfRejectionAsync(TestDrive(Guid.NewGuid(), inactive, T0.AddHours(30)));
        fields.ShouldBe(new[] { "carModelId", "showroomId" }, ignoreOrder: true);
        model.ShouldNotBe(Guid.Empty);
    }

    // ---------------------------------------------------------------- Possible_Duplicate

    [Fact]
    public async Task Same_phone_type_and_model_within_24_hours_is_flagged_and_linked_with_an_ordinary_response()
    {
        var first = await SubmitAsync(Consultation());
        TestClock.Set(T0.AddHours(23).AddMinutes(59).AddSeconds(59));
        var second = await SubmitAsync(Consultation("+84 912 345 678"));

        CodeShape.IsMatch(second.ReferenceCode).ShouldBeTrue();
        second.ReferenceCode.ShouldNotBe(first.ReferenceCode);
        var leads = await AllLeadsAsync();
        leads[0].IsPossibleDuplicate.ShouldBeFalse();
        leads[1].IsPossibleDuplicate.ShouldBeTrue();
        leads[1].DuplicateOfId.ShouldBe(leads[0].Id);
        leads[1].Status.ShouldBe(LeadStatus.New);
    }

    [Fact]
    public async Task A_lead_after_24_hours_and_one_second_is_not_a_duplicate()
    {
        await SubmitAsync(Consultation());
        TestClock.Set(T0.AddHours(24).AddSeconds(1));
        await SubmitAsync(Consultation());
        (await AllLeadsAsync()).ShouldAllBe(l => !l.IsPossibleDuplicate);
    }

    [Fact]
    public async Task Different_phone_type_or_model_is_not_a_duplicate()
    {
        var model = await CreatePublishedModelAsync();
        var showroom = await CreateShowroomAsync();
        await SubmitAsync(Consultation());
        await SubmitAsync(Consultation("0988888888"));
        await SubmitAsync(Consultation(carModelId: model));
        await SubmitAsync(TestDrive(model, showroom, T0.AddHours(30)));
        await SubmitAsync(new SubmitLeadInput { Type = LeadType.ShowroomContact, FullName = "An Bình", Phone = "0912345678", Message = "Cho tôi hỏi giờ mở cửa", ShowroomId = showroom, Consent = true });
        (await AllLeadsAsync()).ShouldAllBe(l => !l.IsPossibleDuplicate);
    }

    [Fact]
    public async Task Honeypot_lead_is_saved_as_Spam_looks_like_a_normal_response_and_never_counts_for_duplicates()
    {
        var honey = Consultation();
        honey.Honeypot = true;
        var spam = await SubmitAsync(honey);
        CodeShape.IsMatch(spam.ReferenceCode).ShouldBeTrue();

        // Lead thật sau Spam cùng số điện thoại KHÔNG bị gắn duplicate (Spam bị loại khỏi so khớp).
        var real = await SubmitAsync(Consultation());
        var leads = await AllLeadsAsync();
        leads.Single(l => l.ReferenceCode == spam.ReferenceCode).Status.ShouldBe(LeadStatus.Spam);
        leads.Single(l => l.ReferenceCode == real.ReferenceCode).IsPossibleDuplicate.ShouldBeFalse();

        // Honeypot sau Lead thật cũng không gắn duplicate.
        var honey2 = Consultation();
        honey2.Honeypot = true;
        await SubmitAsync(honey2);
        (await AllLeadsAsync()).Where(l => l.Status == LeadStatus.Spam).ShouldAllBe(l => !l.IsPossibleDuplicate);
    }

    [Fact]
    public async Task Honeypot_with_unusable_data_returns_a_fake_code_without_storing_anything()
    {
        var result = await SubmitAsync(new SubmitLeadInput { Type = LeadType.Consultation, FullName = "", Phone = "x", Honeypot = true });
        CodeShape.IsMatch(result.ReferenceCode).ShouldBeTrue();
        (await AllLeadsAsync()).ShouldBeEmpty();
    }

    [Fact]
    public async Task Duplicate_lookup_is_backed_by_a_partial_index_that_skips_spam()
    {
        // Bảng nhỏ trong test thì planner có thể chọn seq scan; kiểm định nghĩa index thay cho kế hoạch.
        var def = await WithDbAsync(async db =>
        {
            var conn = db.Database.GetDbConnection();
            if (conn.State != ConnectionState.Open)
            {
                await conn.OpenAsync();
            }
            await using var cmd = conn.CreateCommand();
            cmd.Transaction = db.Database.CurrentTransaction?.GetDbTransaction();
            cmd.CommandText = "SELECT indexdef FROM pg_indexes WHERE indexname = '" + LeadConstraints.DuplicateIndex + "'";
            return (string?)await cmd.ExecuteScalarAsync();
        });
        def.ShouldNotBeNull();
        def.ShouldContain("phone_normalized, type, car_model_id, creation_time DESC");
        def.ShouldContain("WHERE");
        def.ShouldContain("Spam");
    }

    [Fact]
    public async Task Reference_codes_are_unique_across_many_leads()
    {
        for (var i = 0; i < 25; i++)
        {
            await SubmitAsync(Consultation($"09{i:D8}", name: "Nguyễn An"));
        }

        var codes = (await AllLeadsAsync()).Select(l => l.ReferenceCode).ToList();
        codes.Distinct().Count().ShouldBe(25);
    }
}
