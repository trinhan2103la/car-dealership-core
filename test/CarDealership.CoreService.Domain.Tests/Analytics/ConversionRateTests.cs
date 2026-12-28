using System;
using Shouldly;
using Xunit;

namespace CarDealership.CoreService.Analytics;

/// <summary>Task 8.22 (Req 20.9): Conversion_Rate, mẫu số 0, làm tròn 2 chữ số half-away-from-zero bằng <c>decimal</c>.</summary>
public class ConversionRateTests
{
    [Fact]
    public void Zero_denominator_is_undefined_not_zero_percent()
    {
        ConversionRate.Compute(0, 0).ShouldBeNull();
        ConversionRate.Compute(5, 0).ShouldBeNull();
        ConversionRate.UndefinedLabel.ShouldBe("Không xác định");
    }

    [Theory]
    [InlineData(0, 10, "0.00")]
    [InlineData(1, 4, "25.00")]
    [InlineData(1, 3, "33.33")]
    [InlineData(2, 3, "66.67")]
    [InlineData(10, 10, "100.00")]
    [InlineData(30, 10, "300.00")] // Lead có thể nhiều hơn Visit (Lead không qua web); không chặn ở 100%
    public void Rounds_to_two_decimals(long lead, long visits, string expected)
    {
        ConversionRate.Compute(lead, visits).ShouldBe(decimal.Parse(expected, System.Globalization.CultureInfo.InvariantCulture));
    }

    [Theory]
    [InlineData(1, 8000, "0.01")] // 0.0125 -> 0.01
    [InlineData(1, 16000, "0.01")] // 0.00625 -> 0.01
    [InlineData(1, 20000, "0.01")] // 0.005 đúng biên -> làm tròn ra xa 0 (banker's cho 0.00)
    [InlineData(3, 2000, "0.15")] // 0.15 (không phải biên)
    [InlineData(1, 40000, "0.00")] // 0.0025 -> 0.00
    [InlineData(3, 40000, "0.01")] // 0.0075 -> 0.01
    [InlineData(5, 40000, "0.01")] // 0.0125 -> 0.01
    [InlineData(7, 40000, "0.02")] // 0.0175 -> 0.02
    [InlineData(1, 800, "0.13")] // 0.125 đúng biên -> 0.13 (banker's cho 0.12)
    public void Midpoint_rounds_away_from_zero(long lead, long visits, string expected)
    {
        ConversionRate.Compute(lead, visits).ShouldBe(decimal.Parse(expected, System.Globalization.CultureInfo.InvariantCulture));
    }

    [Fact]
    public void Negative_inputs_are_rejected()
    {
        Should.Throw<ArgumentOutOfRangeException>(() => ConversionRate.Compute(-1, 10));
        Should.Throw<ArgumentOutOfRangeException>(() => ConversionRate.Compute(1, -10));
    }

    [Fact]
    public void Very_large_values_do_not_overflow()
    {
        ConversionRate.Compute(long.MaxValue, 1).ShouldNotBeNull();
        ConversionRate.Compute(1, long.MaxValue).ShouldBe(0m);
    }
}
