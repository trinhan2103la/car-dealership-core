using System;
using System.Collections.Generic;
using System.Linq;
using FsCheck;
using FsCheck.Fluent;
using Xunit;
using Check = FsCheck.Check;

namespace CarDealership.CoreService.Identity.Login;

/// <summary>
/// Property 16 (task 2.10, Req 14.1, 14.4, 14.5): với mọi chuỗi lần đăng nhập có thời điểm (khoảng cách sinh quanh các biên
/// 15:00 của cửa sổ sai và thời gian khóa), <see cref="LoginAttemptPolicy.Evaluate"/> bằng một mô hình tham chiếu viết theo
/// cách khác (đếm lại các lần sai kể từ lần đặt lại cuối trong 15 phút tính đến lần sai hiện tại, thay vì cửa sổ trượt).
/// Thêm các tính chất: đang khóa thì đúng mật khẩu cũng không mở khóa; thêm lần đăng nhập trong lúc khóa không đổi kết quả.
/// </summary>
public class LoginAttemptPolicyProperties
{
    private static Config Runs(int n) => Config.QuickThrowOnFailure.WithMaxTest(n);
    private static readonly DateTime Start = new(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan Lock = TimeSpan.FromMinutes(15);

    private static readonly Gen<TimeSpan> Gap = Gen.Elements(
        TimeSpan.Zero, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(2),
        TimeSpan.FromSeconds(3 * 60 + 45), TimeSpan.FromMinutes(4), TimeSpan.FromSeconds(14 * 60 + 59),
        TimeSpan.FromMinutes(15), TimeSpan.FromSeconds(15 * 60 + 1), TimeSpan.FromMinutes(20));

    private static readonly Arbitrary<(List<LoginAttemptEntry> History, DateTime Now)> Scenarios =
        (from steps in (from gap in Gap
                        from ok in Gen.Frequency((4, Gen.Constant(false)), (1, Gen.Constant(true)))
                        select (gap, ok)).ArrayOf()
         from tail in Gap
         select Build(steps, tail)).ToArbitrary();

    private static (List<LoginAttemptEntry>, DateTime) Build((TimeSpan Gap, bool Ok)[] steps, TimeSpan tail)
    {
        var t = Start;
        var history = new List<LoginAttemptEntry>();
        foreach (var (gap, ok) in steps.Take(30))
        {
            t += gap;
            history.Add(new LoginAttemptEntry(t, ok));
        }
        return (history, t + tail);
    }

    /// <summary>
    /// Mô hình tham chiếu: giữ MỌI lần sai kể từ lần đặt lại cuối (không cắt), mỗi lần sai đếm lại các lần sai trong 15 phút
    /// tính tới nó; ≥ 5 thì khóa. Lần đăng nhập trong lúc khóa bị bỏ qua; đúng mật khẩu hoặc hết khóa thì đặt lại.
    /// </summary>
    private static LoginDecision Reference(IReadOnlyList<LoginAttemptEntry> history, DateTime now)
    {
        DateTime? lockedUntil = null;
        var failures = new List<DateTime>();
        foreach (var a in history.OrderBy(x => x.AttemptedAt))
        {
            if (lockedUntil is { } until)
            {
                if (a.AttemptedAt < until) continue;
                lockedUntil = null;
                failures = new List<DateTime>();
            }
            if (a.Succeeded) { failures = new List<DateTime>(); continue; }
            failures.Add(a.AttemptedAt);
            if (failures.Count(f => a.AttemptedAt - f <= Window) >= LoginAttemptPolicy.MaxConsecutiveFailures)
            {
                lockedUntil = a.AttemptedAt + Lock;
                failures = new List<DateTime>();
            }
        }
        if (lockedUntil is { } u)
        {
            return now < u ? new LoginDecision(true, u, 0) : new LoginDecision(false, null, 0);
        }
        var last = failures.Count == 0 ? (DateTime?)null : failures[^1];
        return new LoginDecision(false, null, last is null ? 0 : failures.Count(f => last.Value - f <= Window));
    }

    [Fact]
    public void Policy_matches_the_reference_model()
    {
        Check.One(Runs(3000), Prop.ForAll(Scenarios, s =>
            LoginAttemptPolicy.Evaluate(s.History, s.Now) == Reference(s.History, s.Now)));
    }

    [Fact]
    public void Five_failures_within_fifteen_minutes_lock_for_fifteen_minutes_counted_from_the_fifth()
    {
        var gen = (from gaps in Gen.Choose(0, 225).ArrayOf(4) select gaps).ToArbitrary(); // tổng ≤ 15:00 (4 × 225 s)
        Check.One(Runs(1000), Prop.ForAll(gen, gaps =>
        {
            var t = Start;
            var history = new List<LoginAttemptEntry> { new(t, false) };
            foreach (var g in gaps)
            {
                t = t.AddSeconds(g);
                history.Add(new LoginAttemptEntry(t, false));
            }
            var atFifth = LoginAttemptPolicy.Evaluate(history, t);
            var justBefore = LoginAttemptPolicy.Evaluate(history, t + Lock - TimeSpan.FromTicks(1));
            var atExpiry = LoginAttemptPolicy.Evaluate(history, t + Lock);
            return atFifth.IsLocked && atFifth.LockedUntil == t + Lock && justBefore.IsLocked && !atExpiry.IsLocked
                   && atExpiry.ConsecutiveFailures == 0;
        }));
    }

    [Fact]
    public void Attempts_during_a_lock_change_nothing_even_with_the_right_password()
    {
        var gen = (from offsets in Gen.Choose(0, 840).ArrayOf() // tới thời điểm đánh giá (khóa còn 1 phút)
                   from oks in Gen.Elements(true, false).ArrayOf()
                   select (offsets, oks)).ToArbitrary();
        Check.One(Runs(1000), Prop.ForAll(gen, x =>
        {
            var history = Enumerable.Range(0, 5).Select(i => new LoginAttemptEntry(Start.AddMinutes(i), false)).ToList();
            var lockedAt = Start.AddMinutes(4);
            var before = LoginAttemptPolicy.Evaluate(history, lockedAt.AddMinutes(14));
            var extra = x.offsets.Take(10).Select((o, i) =>
                new LoginAttemptEntry(lockedAt.AddSeconds(o), i < x.oks.Length && x.oks[i])).ToList();
            var after = LoginAttemptPolicy.Evaluate(history.Concat(extra), lockedAt.AddMinutes(14));
            return before.IsLocked && after == before;
        }));
    }
}
