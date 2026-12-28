using System;
using System.Numerics;
using FsCheck;
using FsCheck.Fluent;
using Xunit;
using Check = FsCheck.Check;

namespace CarDealership.CoreService.Analytics;

/// <summary>
/// Property 29 (task 8.24, Req 20.9): với mọi <c>leadCount ≥ 0</c> và <c>denominator ≥ 0</c> (gồm 0 và giá trị rất lớn),
/// Conversion_Rate là "Không xác định" khi mẫu số 0; ngược lại bằng <c>Lead / Visit × 100</c> làm tròn 2 chữ số half-away-from-zero.
/// Tham chiếu tính bằng số nguyên <see cref="BigInteger"/> (không dùng <c>decimal</c> hay <c>double</c> nên độc lập với cài đặt).
/// </summary>
public class ConversionRateProperties
{
    private static Config Runs(int n) => Config.QuickThrowOnFailure.WithMaxTest(n);

    private static readonly Gen<long> Count = Gen.Frequency(
        (3, Gen.Choose(0, 1000).Select(x => (long)x)),
        (2, Gen.Choose(0, 200_000).Select(x => (long)x)),
        (1, Gen.Elements(0L, 1L, 2L, 7L, 199L, 200L, 20_000L, 40_000L, int.MaxValue, 1L << 40, long.MaxValue / 1000, long.MaxValue)));

    private static readonly Arbitrary<(long Lead, long Denominator)> Pairs =
        (from lead in Count from den in Count select (lead, den)).ToArbitrary();

    /// <summary>
    /// round_half_up(lead × 100 / den, 2) = floor((lead × 10000 × 2 + den) / (2 × den)) / 100, tính chính xác bằng số nguyên.
    /// Với số không âm, "làm tròn ra xa 0" cùng nghĩa với "làm tròn nửa lên".
    /// </summary>
    private static decimal Reference(long lead, long den)
    {
        var hundredths = (new BigInteger(lead) * 10_000 * 2 + den) / (2 * new BigInteger(den));
        return (decimal)hundredths / 100m;
    }

    [Fact]
    public void Undefined_when_denominator_is_zero_otherwise_matches_the_integer_reference()
    {
        Check.One(Runs(1000), Prop.ForAll(Pairs, p =>
        {
            var actual = ConversionRate.Compute(p.Lead, p.Denominator);
            return p.Denominator == 0
                ? actual is null
                : actual == Reference(p.Lead, p.Denominator);
        }));
    }

    [Fact]
    public void Result_has_at_most_two_decimals_and_is_never_negative()
    {
        Check.One(Runs(1000), Prop.ForAll(Pairs, p =>
        {
            var actual = ConversionRate.Compute(p.Lead, p.Denominator);
            return actual is null
                ? p.Denominator == 0
                : actual >= 0m && actual == Math.Round(actual.Value, 2, MidpointRounding.AwayFromZero);
        }));
    }

    [Fact]
    public void Exact_midpoints_round_up_for_every_multiple_of_the_boundary()
    {
        // lead / den × 100 = k + 0.5 centièmes ⇔ den = 20000 × m, lead = (2k + 1) × m: luôn là biên .005 chính xác.
        var arb = (from k in Gen.Choose(0, 5000) from m in Gen.Choose(1, 50) select (k, m)).ToArbitrary();
        Check.One(Runs(1000), Prop.ForAll(arb, x =>
        {
            long den = 20_000L * x.m;
            long lead = (2L * x.k + 1) * x.m;
            return ConversionRate.Compute(lead, den) == (x.k + 1) / 100m;
        }));
    }
}
