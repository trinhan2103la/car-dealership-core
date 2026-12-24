using System;
using System.Linq;
using Shouldly;
using Xunit;

namespace CarDealership.CoreService.Leads;

/// <summary>Task 7.12 (Req 5.5): cửa sổ [now+24h, now+60 ngày] gồm hai biên và giờ mở cửa theo Asia/Ho_Chi_Minh (UTC+7).</summary>
public class TestDriveWindowTests
{
    private static readonly DateTime Now = new(2026, 12, 1, 3, 0, 0, DateTimeKind.Utc);

    private static readonly OpeningWindow[] Hours = Enum.GetValues<DayOfWeek>()
        .Select(d => d == DayOfWeek.Sunday
            ? new OpeningWindow(d, true, null, null)
            : new OpeningWindow(d, false, new TimeOnly(0, 0), new TimeOnly(23, 59)))
        .ToArray();

    [Fact]
    public void Exactly_24_hours_is_accepted_and_one_second_less_is_too_soon()
    {
        TestDriveWindow.Check(Now.AddHours(24), Now, Hours).ShouldBe(TestDriveWindow.Problem.None);
        TestDriveWindow.Check(Now.AddHours(24).AddSeconds(-1), Now, Hours).ShouldBe(TestDriveWindow.Problem.TooSoon);
        TestDriveWindow.Check(Now.AddHours(23).AddMinutes(59), Now, Hours).ShouldBe(TestDriveWindow.Problem.TooSoon);
    }

    [Fact]
    public void Exactly_60_days_is_accepted_and_one_second_more_is_too_far()
    {
        // Now + 60 ngày = thứ Hai 2027-01-30 10:00 GMT+7 (không phải Chủ nhật).
        TestDriveWindow.Check(Now.AddDays(60), Now, Hours).ShouldBe(TestDriveWindow.Problem.None);
        TestDriveWindow.Check(Now.AddDays(60).AddSeconds(1), Now, Hours).ShouldBe(TestDriveWindow.Problem.TooFar);
    }

    [Fact]
    public void Opening_hours_are_inclusive_and_use_gmt_plus_7_not_utc()
    {
        var hours = Enum.GetValues<DayOfWeek>().Select(d => new OpeningWindow(d, false, new TimeOnly(8, 0), new TimeOnly(17, 0))).ToArray();
        // 08:00 GMT+7 = 01:00 UTC
        TestDriveWindow.IsWithinOpeningHours(new DateTime(2026, 12, 3, 1, 0, 0, DateTimeKind.Utc), hours).ShouldBeTrue();
        TestDriveWindow.IsWithinOpeningHours(new DateTime(2026, 12, 3, 0, 59, 59, DateTimeKind.Utc), hours).ShouldBeFalse();
        TestDriveWindow.IsWithinOpeningHours(new DateTime(2026, 12, 3, 10, 0, 0, DateTimeKind.Utc), hours).ShouldBeTrue(); // 17:00
        TestDriveWindow.IsWithinOpeningHours(new DateTime(2026, 12, 3, 10, 0, 1, DateTimeKind.Utc), hours).ShouldBeFalse();
        // 09:00 UTC = 16:00 GMT+7 → mở; 02:00 UTC = 09:00 → mở; 23:00 UTC = 06:00 hôm sau → đóng.
        TestDriveWindow.IsWithinOpeningHours(new DateTime(2026, 12, 3, 23, 0, 0, DateTimeKind.Utc), hours).ShouldBeFalse();
    }

    [Fact]
    public void Day_of_week_follows_the_local_date_around_midnight()
    {
        // Thứ Bảy 2026-12-05 23:30 GMT+7 = 16:30 UTC cùng ngày; Chủ nhật 00:30 GMT+7 = Thứ Bảy 17:30 UTC.
        var hours = Enum.GetValues<DayOfWeek>()
            .Select(d => d == DayOfWeek.Sunday ? new OpeningWindow(d, true, null, null) : new OpeningWindow(d, false, new TimeOnly(0, 0), new TimeOnly(23, 59)))
            .ToArray();
        TestDriveWindow.IsWithinOpeningHours(new DateTime(2026, 12, 5, 16, 30, 0, DateTimeKind.Utc), hours).ShouldBeTrue();
        TestDriveWindow.IsWithinOpeningHours(new DateTime(2026, 12, 5, 17, 30, 0, DateTimeKind.Utc), hours).ShouldBeFalse();
    }

    [Fact]
    public void Closed_day_or_missing_day_is_never_open()
    {
        TestDriveWindow.IsWithinOpeningHours(Now, Array.Empty<OpeningWindow>()).ShouldBeFalse();
        TestDriveWindow.IsWithinOpeningHours(Now, new[] { new OpeningWindow(DayOfWeek.Tuesday, true, null, null) }).ShouldBeFalse();
    }

    [Fact]
    public void Describe_returns_a_vietnamese_message_for_every_problem()
    {
        foreach (var p in new[] { TestDriveWindow.Problem.TooSoon, TestDriveWindow.Problem.TooFar, TestDriveWindow.Problem.OutsideOpeningHours })
        {
            TestDriveWindow.Describe(p).ShouldNotBeNullOrWhiteSpace();
        }

        TestDriveWindow.Describe(TestDriveWindow.Problem.None).ShouldBeEmpty();
    }
}