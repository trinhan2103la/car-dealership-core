using System;

namespace CarDealership.CoreService.Analytics;

/// <summary>
/// Conversion_Rate (Req 20.9): <c>Lead_Count / Visit_Count × 100</c>, làm tròn 2 chữ số thập phân half-away-from-zero, kiểu
/// <c>decimal</c> (không dùng <c>double</c> để biên <c>.005</c> không sai). Mẫu số 0 thì "Không xác định" (<c>null</c>), không
/// phải 0%.
/// </summary>
public static class ConversionRate
{
    public const string UndefinedLabel = "Không xác định";
    public const int Decimals = 2;

    /// <returns>Phần trăm đã làm tròn, hoặc <c>null</c> khi <paramref name="denominator"/> bằng 0 ("Không xác định").</returns>
    public static decimal? Compute(long numerator, long denominator)
    {
        if (numerator < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(numerator), "Tử số không được âm.");
        }
        if (denominator < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(denominator), "Mẫu số không được âm.");
        }
        if (denominator == 0)
        {
            return null;
        }
        return Math.Round(numerator * 100m / denominator, Decimals, MidpointRounding.AwayFromZero);
    }
}
