using System;

namespace CarDealership.CoreService.Text;

/// <summary>URL tuyệt đối scheme <c>https</c>, dài tối đa 2048 ký tự, không có khoảng trắng (Req 16.3).</summary>
public static class HttpsUrl
{
    public const int MaxLength = 2048;

    public static bool IsValid(string? value)
    {
        if (string.IsNullOrEmpty(value) || value.Length > MaxLength)
        {
            return false;
        }

        foreach (var ch in value)
        {
            if (char.IsWhiteSpace(ch) || char.IsControl(ch))
            {
                return false;
            }
        }

        return Uri.TryCreate(value, UriKind.Absolute, out var uri)
               && uri.Scheme == Uri.UriSchemeHttps
               && !string.IsNullOrEmpty(uri.Host);
    }
}