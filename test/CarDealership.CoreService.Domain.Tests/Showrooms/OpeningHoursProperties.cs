using System;
using System.Collections.Generic;
using System.Linq;
using FsCheck;
using FsCheck.Fluent;
using Xunit;

namespace CarDealership.CoreService.Showrooms.Properties;

/// <summary>
/// Property 6 (task 4.2, Req 11.2, 11.3): lịch giờ mở cửa được chấp nhận khi và chỉ khi đủ 7 ngày, mỗi ngày đúng một lần
/// và hợp lệ (đóng cửa cả ngày hoặc mở &lt; đóng); tập trường lỗi đúng bằng tập ngày sai (thiếu, trùng, mở ≥ đóng).
/// Đặc tả viết lại độc lập với <see cref="OpeningHours.Create"/>: đếm theo ngày và so phút trong ngày.
/// </summary>
public class OpeningHoursProperties
{
    private static readonly string[] Days = { "monday", "tuesday", "wednesday", "thursday", "friday", "saturday", "sunday" };

    private static Config Runs(int n) => Config.QuickThrowOnFailure.WithMaxTest(n);

    private static string Fmt(int minuteOfDay) => $"{minuteOfDay / 60:00}:{minuteOfDay % 60:00}";

    /// <summary>Một ngày với giờ ngẫu nhiên (mở/đóng độc lập nên khoảng một nửa số ngày có mở ≥ đóng) và cờ đóng cửa.</summary>
    private static Gen<DayHoursInput> ItemFor(string day) =>
        from closed in Gen.Elements(true, false)
        from open in Gen.Choose(0, 1439)
        from close in Gen.Choose(0, 1439)
        select new DayHoursInput(day, closed, Fmt(open), Fmt(close));

    private static Gen<List<DayHoursInput>> Seq(IEnumerable<Gen<DayHoursInput>> gens) =>
        gens.Aggregate(Gen.Constant(new List<DayHoursInput>()), (acc, g) => from list in acc from x in g select new List<DayHoursInput>(list) { x });

    /// <summary>Lịch 0–8 mục: lúc là hoán vị đủ 7 ngày (để trúng nhánh hợp lệ), lúc là ngày bốc ngẫu nhiên có thể thiếu hoặc trùng.</summary>
    private static readonly Gen<List<DayHoursInput>> Schedules =
        Gen.Frequency(
            (3, from keys in Gen.Choose(0, 1_000_000).ArrayOf(7)
                from items in Seq(Days.Select((d, i) => (d, k: keys[i])).OrderBy(x => x.k).Select(x => ItemFor(x.d)))
                select items),
            (2, from n in Gen.Choose(0, 8)
                from picks in Gen.Choose(0, 6).ArrayOf(n)
                from items in Seq(picks.Select(i => ItemFor(Days[i])))
                select items));

    private static int Minutes(string hhmm) => int.Parse(hhmm[..2]) * 60 + int.Parse(hhmm[3..]);

    private static HashSet<string> ExpectedErrorDays(List<DayHoursInput> items)
    {
        var bad = new HashSet<string>();
        foreach (var day in Days)
        {
            var rows = items.Where(i => i.Day == day).ToList();
            var wrong = rows.Count != 1 || (!rows[0].Closed && Minutes(rows[0].Open!) >= Minutes(rows[0].Close!));
            if (wrong)
            {
                bad.Add($"openingHours.{day}");
            }
        }

        return bad;
    }

    [Fact]
    public void Accepted_iff_seven_valid_days_and_error_set_equals_invalid_day_set()
    {
        Check.One(Runs(2000), Prop.ForAll(Schedules.ToArbitrary(), items =>
        {
            var result = OpeningHours.Create(items);
            var expected = ExpectedErrorDays(items);
            var actual = result.Errors.Members.ToHashSet();

            var accepted = result.Value is not null;
            return accepted == (expected.Count == 0)
                   && actual.SetEquals(expected)
                   && (!accepted || result.Value!.Days.Count == 7);
        }));
    }

    [Fact]
    public void Accepted_schedules_keep_every_day_exactly_as_given()
    {
        Check.One(Runs(1000), Prop.ForAll(Schedules.ToArbitrary(), items =>
        {
            var result = OpeningHours.Create(items);
            if (result.Value is null)
            {
                return true;
            }

            return items.All(i =>
            {
                OpeningHours.TryParseDay(i.Day, out var day);
                var stored = result.Value.For(day);
                return i.Closed
                    ? stored is { Closed: true, Open: null, Close: null }
                    : !stored.Closed && OpeningHours.FormatTime(stored.Open!.Value) == i.Open && OpeningHours.FormatTime(stored.Close!.Value) == i.Close;
            });
        }));
    }
}