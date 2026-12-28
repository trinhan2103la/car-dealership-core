using System;
using System.Linq;
using Shouldly;
using Xunit;

namespace CarDealership.CoreService.Analytics;

/// <summary>Task 8.12 (Req 19.2, 19.3, 25.13): đếm Lead theo ngày tạo (giờ VN), loại Spam và Demo_Data, Test_Drive theo trạng thái hiện tại.</summary>
public class LeadAggregatorTests
{
    private static readonly DateOnly D = new(2026, 12, 1);
    private static readonly Guid Showroom = Guid.Parse("00000000-0000-0000-0000-0000000000a1");
    private static readonly Guid Model = Guid.Parse("00000000-0000-0000-0000-0000000000c1");

    private static LeadFact Lead(
        string type = "Consultation", string status = "New", bool demo = false, Guid? showroom = null, Guid? model = null, string at = "2026-12-01 10:00:00") =>
        new(type, status, demo, showroom, model, TrafficAggregatorTests.Vn(at));

    [Fact]
    public void Leads_are_counted_by_type_showroom_and_car_model_and_missing_dimensions_use_the_zero_guid()
    {
        var rows = LeadAggregator.ComputeLeads(new[]
        {
            Lead(), Lead(), Lead("TestDrive", "Registered", showroom: Showroom, model: Model), Lead("ShowroomContact", showroom: Showroom),
        }, D, includeDemo: true);

        rows.Select(r => (r.LeadType, r.ShowroomId, r.CarModelId, r.IsDemo, r.Count)).ShouldBe(new[]
        {
            ("Consultation", Guid.Empty, Guid.Empty, false, 2),
            ("ShowroomContact", Showroom, Guid.Empty, false, 1),
            ("TestDrive", Showroom, Model, false, 1),
        });
        rows.ShouldAllBe(r => r.Day == D);
    }

    [Fact]
    public void Spam_leads_are_excluded_from_leads_and_test_drives()
    {
        var facts = new[] { Lead(status: "Spam"), Lead("TestDrive", "Spam", showroom: Showroom, model: Model), Lead() };

        LeadAggregator.ComputeLeads(facts, D, includeDemo: true).Sum(r => r.Count).ShouldBe(1);
        LeadAggregator.ComputeTestDrives(facts, D, includeDemo: true).ShouldBeEmpty();
    }

    [Fact]
    public void Demo_data_is_excluded_in_real_data_mode_and_kept_apart_by_the_is_demo_key_otherwise()
    {
        var facts = new[] { Lead(demo: true), Lead(demo: true), Lead(), Lead("TestDrive", "Registered", demo: true, showroom: Showroom, model: Model) };

        LeadAggregator.ComputeLeads(facts, D, includeDemo: false).Select(r => (r.LeadType, r.IsDemo, r.Count)).ShouldBe(new[] { ("Consultation", false, 1) });
        LeadAggregator.ComputeTestDrives(facts, D, includeDemo: false).ShouldBeEmpty();

        LeadAggregator.ComputeLeads(facts, D, includeDemo: true).Select(r => (r.LeadType, r.IsDemo, r.Count)).ShouldBe(new[]
        {
            ("Consultation", false, 1), ("Consultation", true, 2), ("TestDrive", true, 1),
        });
    }

    [Fact]
    public void Leads_are_counted_on_their_creation_day_in_Vietnam_time()
    {
        // 2026-12-01 23:59:59 VN còn thuộc ngày 1; 00:00:00 ngày 2 thuộc ngày 2 (17:00 UTC ngày 1 là 00:00 ngày 2 VN).
        var facts = new[] { Lead(at: "2026-12-01 00:00:00"), Lead(at: "2026-12-01 23:59:59"), Lead(at: "2026-12-02 00:00:00"), Lead(at: "2026-11-30 23:59:59") };

        LeadAggregator.ComputeLeads(facts, D, includeDemo: true).Sum(r => r.Count).ShouldBe(2);
        LeadAggregator.ComputeLeads(facts, new DateOnly(2026, 12, 2), includeDemo: true).Sum(r => r.Count).ShouldBe(1);
    }

    [Fact]
    public void Test_drives_are_counted_by_current_status_on_the_lead_creation_day()
    {
        var created = "2026-12-01 09:00:00";
        var before = new[] { Lead("TestDrive", "Registered", showroom: Showroom, model: Model, at: created) };
        var after = new[] { Lead("TestDrive", "Confirmed", showroom: Showroom, model: Model, at: created) };

        LeadAggregator.ComputeTestDrives(before, D, true).Select(r => (r.Status, r.Count)).ShouldBe(new[] { ("Registered", 1) });
        // Đổi trạng thái sau đó không đổi ngày tính, chỉ đổi dòng trạng thái; chạy lại cho ngày tạo ra dòng mới.
        LeadAggregator.ComputeTestDrives(after, D, true).Select(r => (r.Status, r.Count)).ShouldBe(new[] { ("Confirmed", 1) });
        LeadAggregator.ComputeTestDrives(after, new DateOnly(2026, 12, 3), true).ShouldBeEmpty();
    }

    [Fact]
    public void Only_test_drive_type_leads_appear_in_test_drive_rows_and_all_four_statuses_are_kept_separate()
    {
        var facts = new[]
        {
            Lead(), Lead("TestDrive", "Registered"), Lead("TestDrive", "Confirmed"), Lead("TestDrive", "Completed"), Lead("TestDrive", "Cancelled"), Lead("TestDrive", "Cancelled"),
        };

        LeadAggregator.ComputeTestDrives(facts, D, true).Select(r => (r.Status, r.Count)).ShouldBe(new[]
        {
            ("Cancelled", 2), ("Completed", 1), ("Confirmed", 1), ("Registered", 1),
        });
    }

    [Fact]
    public void Result_does_not_depend_on_input_order()
    {
        var facts = new[] { Lead(), Lead("TestDrive", "Registered", showroom: Showroom), Lead("ShowroomContact", showroom: Showroom), Lead(demo: true) };

        LeadAggregator.ComputeLeads(facts, D, true).Select(r => (r.LeadType, r.IsDemo, r.Count))
            .ShouldBe(LeadAggregator.ComputeLeads(facts.Reverse(), D, true).Select(r => (r.LeadType, r.IsDemo, r.Count)));
    }
}
