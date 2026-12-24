using System;
using System.Collections.Generic;
using System.Linq;
using FsCheck;
using FsCheck.Fluent;
using Volo.Abp;
using Xunit;
using Check = FsCheck.Check;

namespace CarDealership.CoreService.Leads;

/// <summary>
/// Property test cho Leads (task 7.10, 7.11, 7.13): hai bảng chuyển trạng thái khớp bảng tham chiếu viết độc lập; timestamp lái
/// thử chỉ ghi một lần; cửa sổ thời gian và giờ mở cửa khớp mô hình tham chiếu.
/// </summary>
public class LeadProperties
{
    private static Config Runs(int n) => Config.QuickThrowOnFailure.WithMaxTest(n);

    private static readonly DateTime Now = new(2026, 12, 1, 3, 0, 0, DateTimeKind.Utc);

    private static readonly HashSet<(LeadStatus, LeadStatus)> LeadReference = new()
    {
        (LeadStatus.New, LeadStatus.Contacted), (LeadStatus.New, LeadStatus.Closed), (LeadStatus.New, LeadStatus.Spam),
        (LeadStatus.Contacted, LeadStatus.Closed), (LeadStatus.Contacted, LeadStatus.Spam),
    };

    private static readonly HashSet<(LeadStatus, LeadStatus)> TestDriveReference = new()
    {
        (LeadStatus.Registered, LeadStatus.Confirmed), (LeadStatus.Registered, LeadStatus.Cancelled),
        (LeadStatus.Confirmed, LeadStatus.Completed), (LeadStatus.Confirmed, LeadStatus.Cancelled),
    };

    private static readonly Gen<LeadStatus> AnyStatus = Gen.Elements(Enum.GetValues<LeadStatus>());

    private static readonly Arbitrary<(LeadStatus From, LeadStatus To)> Pairs =
        (from f in AnyStatus from t in AnyStatus select (f, t)).ToArbitrary();

    [Fact]
    public void Both_state_machines_match_their_reference_tables_for_every_pair()
    {
        Check.One(Runs(500), Prop.ForAll(Pairs, p =>
            LeadStateMachine.IsAllowed(p.From, p.To) == LeadReference.Contains(p)
            && TestDriveStateMachine.IsAllowed(p.From, p.To) == TestDriveReference.Contains(p)
            && LeadStateMachine.AllowedTargets(p.From).SequenceEqual(LeadReference.Where(x => x.Item1 == p.From).Select(x => x.Item2).OrderBy(s => s))
            && TestDriveStateMachine.AllowedTargets(p.From).SequenceEqual(TestDriveReference.Where(x => x.Item1 == p.From).Select(x => x.Item2).OrderBy(s => s))));
    }

    [Fact]
    public void A_refused_lead_transition_never_changes_the_status()
    {
        Check.One(Runs(300), Prop.ForAll(Pairs, p =>
        {
            var lead = Lead.Create(Guid.NewGuid(), "LD-2612-AAAAAA",
                new LeadInput(LeadType.Consultation, "An Bình", "0912345678", null, null, null, null, null), "+84912345678", Now);
            // Đưa Lead về trạng thái xuất phát nếu đạt được bằng chuyển hợp lệ; nếu không thì bỏ qua mẫu.
            if (p.From == LeadStatus.Contacted)
            {
                lead.ChangeStatus(LeadStatus.Contacted, null);
            }
            else if (p.From != LeadStatus.New)
            {
                return true;
            }

            var before = lead.Status;
            try
            {
                lead.ChangeStatus(p.To, "lý do đủ dài");
                return LeadReference.Contains((before, p.To)) && lead.Status == p.To;
            }
            catch (BusinessException)
            {
                return !LeadReference.Contains((before, p.To)) && lead.Status == before;
            }
        }));
    }

    /// <summary>Chuỗi thao tác lái thử ngẫu nhiên: mỗi timestamp, một khi đã ghi, không bao giờ đổi.</summary>
    [Fact]
    public void Test_drive_timestamps_are_written_once_and_never_overwritten()
    {
        var hours = Enum.GetValues<DayOfWeek>().Select(d => new OpeningWindow(d, false, new TimeOnly(0, 0), new TimeOnly(23, 59))).ToArray();
        var ops = Gen.Choose(0, 2).ArrayOf(12).ToArbitrary();
        Check.One(Runs(300), Prop.ForAll(ops, seq =>
        {
            var lead = Lead.Create(Guid.NewGuid(), "LD-2612-BBBBBB",
                new LeadInput(LeadType.TestDrive, "An Bình", "0912345678", null, null, Guid.NewGuid(), Guid.NewGuid(), Now.AddDays(2)),
                "+84912345678", Now);
            DateTime? confirmed = null, completed = null, cancelled = null;
            var t = Now;
            foreach (var op in seq)
            {
                t = t.AddMinutes(5);
                try
                {
                    switch (op)
                    {
                        case 0: lead.Confirm(t.AddDays(1), t, hours); break;
                        case 1: lead.Complete(t.AddDays(2)); break;
                        default: lead.Cancel("hủy", CancelSource.Customer, t); break;
                    }
                }
                catch (BusinessException)
                {
                    // bị từ chối: không được đổi bất kỳ timestamp nào
                }

                if (confirmed is not null && lead.ConfirmedAt != confirmed) return false;
                if (completed is not null && lead.CompletedAt != completed) return false;
                if (cancelled is not null && lead.CancelledAt != cancelled) return false;
                confirmed = lead.ConfirmedAt;
                completed = lead.CompletedAt;
                cancelled = lead.CancelledAt;
            }

            // Hai trạng thái kết thúc loại trừ nhau.
            return !(lead.CompletedAt is not null && lead.CancelledAt is not null);
        }));
    }

    private sealed record WindowCase(int OffsetMinutes, int OpenMinute, int CloseMinute);

    [Fact]
    public void Window_and_opening_hours_match_a_reference_model()
    {
        var cases = (from off in Gen.Choose(-60, 60 * 24 * 62) // phút so với now: từ -1 giờ tới ~62 ngày
                     from open in Gen.Choose(0, 12 * 60)
                     from close in Gen.Choose(13 * 60, 24 * 60 - 1)
                     select new WindowCase(off, open, close)).ToArbitrary();
        Check.One(Runs(1000), Prop.ForAll(cases, c =>
        {
            var hours = Enum.GetValues<DayOfWeek>()
                .Select(d => new OpeningWindow(d, false, TimeOnly.FromTimeSpan(TimeSpan.FromMinutes(c.OpenMinute)), TimeOnly.FromTimeSpan(TimeSpan.FromMinutes(c.CloseMinute))))
                .ToArray();
            var preferred = Now.AddMinutes(c.OffsetMinutes);
            var minute = (int)(preferred.AddHours(7).TimeOfDay.TotalMinutes);
            var expected =
                preferred < Now.AddHours(24) ? TestDriveWindow.Problem.TooSoon
                : preferred > Now.AddDays(60) ? TestDriveWindow.Problem.TooFar
                : minute >= c.OpenMinute && minute <= c.CloseMinute ? TestDriveWindow.Problem.None
                : TestDriveWindow.Problem.OutsideOpeningHours;
            return TestDriveWindow.Check(preferred, Now, hours) == expected;
        }));
    }
}
