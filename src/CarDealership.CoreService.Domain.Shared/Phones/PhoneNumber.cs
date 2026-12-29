using System;

namespace CarDealership.CoreService.Phones;

/// <summary>
/// Chuẩn hóa số điện thoại Việt Nam thành Normalized_Phone <c>+84</c> + 9 chữ số (Req 11.1, 5.2, 16.3); hàm thuần.
/// Bản TypeScript phải cho kết quả giống hệt trên cùng test vector (<c>test/Domain.Tests/Phones</c>).
/// </summary>
public static class PhoneNumber
{
    /// <summary>Số chữ số thuê bao sau tiền tố quốc gia.</summary>
    public const int SubscriberDigits = 9;

    public const string CountryPrefix = "+84";

    /// <summary>
    /// Nhận <c>0</c>, <c>84</c> hoặc <c>+84</c> + đúng 9 chữ số, bỏ khoảng trắng, dấu chấm, gạch nối; ký tự khác là lỗi. Idempotent.
    /// </summary>
    public static bool TryNormalize(string? input, out string normalized)
    {
        normalized = string.Empty;
        if (string.IsNullOrEmpty(input))
        {
            return false;
        }

        var compact = new System.Text.StringBuilder(input.Length);
        foreach (var ch in input)
        {
            if (ch is ' ' or '.' or '-')
            {
                continue;
            }

            compact.Append(ch);
        }

        var s = compact.ToString();
        string rest;
        if (s.StartsWith("+84", StringComparison.Ordinal))
        {
            rest = s[3..];
        }
        else if (s.StartsWith("84", StringComparison.Ordinal))
        {
            rest = s[2..];
        }
        else if (s.StartsWith('0'))
        {
            rest = s[1..];
        }
        else
        {
            return false;
        }

        if (rest.Length != SubscriberDigits)
        {
            return false;
        }

        foreach (var ch in rest)
        {
            if (ch is < '0' or > '9')
            {
                return false;
            }
        }

        normalized = CountryPrefix + rest;
        return true;
    }

    public static bool IsValid(string? input) => TryNormalize(input, out _);

    /// <summary>Như <see cref="TryNormalize"/> nhưng ném <see cref="FormatException"/> khi sai.</summary>
    public static string Normalize(string? input) =>
        TryNormalize(input, out var normalized)
            ? normalized
            : throw new FormatException("Số điện thoại không hợp lệ.");
}