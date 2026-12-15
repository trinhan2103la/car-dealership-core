using System;
using System.Collections.Generic;
using System.Linq;
using Shouldly;
using Xunit;

namespace CarDealership.CoreService.Showrooms;

/// <summary>Task 4.1 (Req 11.2, 11.3): giờ mở cửa đủ 7 ngày, lỗi liệt kê đúng từng ngày không hợp lệ.</summary>
public class OpeningHoursTests
{
    private static readonly string[] Days =
        { "monday", "tuesday", "wednesday", "thursday", "friday", "saturday", "sunday" };

    private static List<DayHoursInput> Valid() =>
        Days.Select(d => new DayHoursInput(d, false, "08:00", "17:30")).ToList();

    private static List<DayHoursInput> With(string day, DayHoursInput replacement)
    {
        var list = Valid();
        list[Array.IndexOf(Days, day)] = replacement;
        return list;
    }

    private static string[] ErrorMembers(OpeningHoursResult result) => result.Errors.Members.OrderBy(m => m, StringComparer.Ordinal).ToArray();

    [Fact]
    public void Seven_valid_days_create_value_in_week_order()
    {
        var shuffled = Valid();
        shuffled.Reverse();

        var result = OpeningHours.Create(shuffled);

        result.Errors.Any.ShouldBeFalse();
        result.Value!.Days.Select(d => d.Day).ShouldBe(OpeningHours.WeekOrder);
        result.Value.For(DayOfWeek.Monday).Open.ShouldBe(new TimeOnly(8, 0));
        result.Value.For(DayOfWeek.Monday).Close.ShouldBe(new TimeOnly(17, 30));
    }

    [Fact]
    public void Closed_all_day_is_valid_and_ignores_times()
    {
        var result = OpeningHours.Create(With("sunday", new DayHoursInput("sunday", true, "garbage", "99:99")));

        result.Errors.Any.ShouldBeFalse();
        var sunday = result.Value!.For(DayOfWeek.Sunday);
        sunday.Closed.ShouldBeTrue();
        sunday.Open.ShouldBeNull();
        sunday.Close.ShouldBeNull();
    }

    [Fact]
    public void Missing_days_are_each_reported()
    {
        var list = Valid().Where(d => d.Day is not ("tuesday" or "sunday")).ToList();

        var result = OpeningHours.Create(list);

        result.Value.ShouldBeNull();
        ErrorMembers(result).ShouldBe(new[] { "openingHours.sunday", "openingHours.tuesday" });
    }

    [Fact]
    public void Null_or_empty_input_reports_all_seven_days()
    {
        ErrorMembers(OpeningHours.Create(null)).Length.ShouldBe(7);
        ErrorMembers(OpeningHours.Create(new List<DayHoursInput>())).Length.ShouldBe(7);
    }

    [Theory]
    [InlineData("08:00", "08:00")]   // mở bằng đóng
    [InlineData("17:30", "08:00")]   // mở sau đóng
    [InlineData("18:00", "17:59")]
    public void Open_not_before_close_is_rejected_for_that_day_only(string open, string close)
    {
        var result = OpeningHours.Create(With("friday", new DayHoursInput("friday", false, open, close)));

        result.Value.ShouldBeNull();
        ErrorMembers(result).ShouldBe(new[] { "openingHours.friday" });
    }

    [Theory]
    [InlineData(null, "17:00")]
    [InlineData("08:00", null)]
    [InlineData("8:00", "17:00")]
    [InlineData("08:00", "24:00")]
    [InlineData("08:00", "17:60")]
    [InlineData("abc", "17:00")]
    public void Missing_or_malformed_times_are_rejected_for_that_day(string? open, string? close)
    {
        var result = OpeningHours.Create(With("monday", new DayHoursInput("monday", false, open, close)));

        ErrorMembers(result).ShouldBe(new[] { "openingHours.monday" });
    }

    [Fact]
    public void Every_invalid_day_is_listed_in_one_result()
    {
        var list = Valid();
        list[0] = new DayHoursInput("monday", false, "09:00", "09:00");
        list[2] = new DayHoursInput("wednesday", false, "20:00", "08:00");
        list.RemoveAt(4); // friday thiếu

        var result = OpeningHours.Create(list);

        ErrorMembers(result).ShouldBe(new[] { "openingHours.friday", "openingHours.monday", "openingHours.wednesday" });
    }

    [Fact]
    public void Duplicate_day_is_rejected_and_unknown_day_name_is_reported_by_index()
    {
        var list = Valid();
        list.Add(new DayHoursInput("monday", false, "08:00", "17:00"));
        list.Add(new DayHoursInput("funday", false, "08:00", "17:00"));

        var result = OpeningHours.Create(list);

        ErrorMembers(result).ShouldBe(new[] { "openingHours.monday", "openingHours[8].day" });
    }

    [Fact]
    public void Day_names_are_case_insensitive_and_trimmed()
    {
        var list = Valid();
        list[0] = new DayHoursInput("  MONDAY ", false, " 08:00 ", "17:00");

        OpeningHours.Create(list).Errors.Any.ShouldBeFalse();
    }

    [Fact]
    public void FromDays_rejects_broken_invariants()
    {
        Should.Throw<ArgumentException>(() => OpeningHours.FromDays(Array.Empty<DayHours>()));
        Should.Throw<ArgumentException>(() => OpeningHours.FromDays(
            OpeningHours.WeekOrder.Select(d => DayHours.Between(d, new TimeOnly(9, 0), new TimeOnly(9, 0)))));
    }

    [Fact]
    public void IsOpenAt_is_half_open_interval_and_false_on_closed_days()
    {
        var days = OpeningHours.WeekOrder
            .Select(d => d == DayOfWeek.Sunday ? DayHours.ClosedAllDay(d) : DayHours.Between(d, new TimeOnly(8, 0), new TimeOnly(17, 30)))
            .ToList();
        var hours = OpeningHours.FromDays(days);

        // 2026-11-02 là Thứ Hai, 2026-11-08 là Chủ nhật.
        hours.IsOpenAt(new DateTime(2026, 11, 2, 7, 59, 59)).ShouldBeFalse();
        hours.IsOpenAt(new DateTime(2026, 11, 2, 8, 0, 0)).ShouldBeTrue();
        hours.IsOpenAt(new DateTime(2026, 11, 2, 17, 29, 59)).ShouldBeTrue();
        hours.IsOpenAt(new DateTime(2026, 11, 2, 17, 30, 0)).ShouldBeFalse();
        hours.IsOpenAt(new DateTime(2026, 11, 8, 12, 0, 0)).ShouldBeFalse();
    }

    [Fact]
    public void Equality_is_by_content()
    {
        var a = OpeningHours.Uniform(new TimeOnly(8, 0), new TimeOnly(17, 0));
        var b = OpeningHours.Uniform(new TimeOnly(8, 0), new TimeOnly(17, 0));
        var c = OpeningHours.Uniform(new TimeOnly(8, 0), new TimeOnly(18, 0));

        a.ShouldBe(b);
        a.GetHashCode().ShouldBe(b.GetHashCode());
        a.ShouldNotBe(c);
    }
}