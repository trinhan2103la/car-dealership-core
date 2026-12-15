using System.Text.RegularExpressions;

namespace CarDealership.CoreService.Text;

/// <summary>
/// Kiểm định dạng email ở mức dùng được cho form (không thay thế việc gửi thử): <c>local@domain.tld</c>,
/// tối đa 254 ký tự, phần local tối đa 64, không khoảng trắng, miền có ít nhất một dấu chấm (Req 11.1, 16.3).
/// </summary>
public static class EmailAddressRule
{
    public const int MaxLength = 254;
    public const int LocalPartMaxLength = 64;

    private static readonly Regex Pattern = new(
        @"^[A-Za-z0-9.!#$%&'*+/=?^_`{|}~-]+@[A-Za-z0-9](?:[A-Za-z0-9-]*[A-Za-z0-9])?(?:\.[A-Za-z0-9](?:[A-Za-z0-9-]*[A-Za-z0-9])?)+$",
        RegexOptions.CultureInvariant | RegexOptions.Compiled,
        System.TimeSpan.FromMilliseconds(100));

    public static bool IsValid(string? value)
    {
        if (string.IsNullOrEmpty(value) || value.Length > MaxLength)
        {
            return false;
        }

        var at = value.IndexOf('@');
        if (at is < 1 or > LocalPartMaxLength)
        {
            return false;
        }

        return Pattern.IsMatch(value);
    }
}