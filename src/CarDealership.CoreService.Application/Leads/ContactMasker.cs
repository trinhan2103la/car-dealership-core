namespace CarDealership.CoreService.Leads;

/// <summary>
/// Che dữ liệu liên hệ trong danh sách Lead (Req 12.12): SĐT giữ 2 chữ số đầu và 3 chữ số cuối theo dạng nội địa
/// (<c>09xx xxx 123</c>); email giữ ký tự đầu của phần tên và toàn bộ tên miền (<c>n***@example.com</c>).
/// </summary>
public static class ContactMasker
{
    public static string MaskPhone(string? normalized)
    {
        if (string.IsNullOrEmpty(normalized))
        {
            return string.Empty;
        }

        // +84 + 9 chữ số → 0 + 9 chữ số (10 chữ số nội địa).
        var local = normalized.StartsWith("+84", System.StringComparison.Ordinal) ? "0" + normalized[3..] : normalized;
        if (local.Length < 6)
        {
            return new string('x', local.Length);
        }

        var head = local[..2];
        var tail = local[^3..];
        var hiddenMiddle = local.Length - 5;
        // 10 chữ số: "09" + "xx" + " " + "xxx" + " " + "123".
        return hiddenMiddle == 5
            ? $"{head}xx xxx {tail}"
            : $"{head}{new string('x', hiddenMiddle)} {tail}";
    }

    public static string? MaskEmail(string? email)
    {
        if (string.IsNullOrWhiteSpace(email))
        {
            return null;
        }

        var at = email.LastIndexOf('@');
        if (at <= 0)
        {
            return "***";
        }

        return $"{email[0]}***{email[at..]}";
    }
}