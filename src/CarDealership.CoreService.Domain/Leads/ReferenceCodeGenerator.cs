using System;
using System.Security.Cryptography;

namespace CarDealership.CoreService.Leads;

/// <summary>
/// Mã tham chiếu Lead dạng <c>LD-yyMM-XXXXXX</c> (yyMM theo UTC, 6 ký tự). Bảng chữ bỏ các ký tự dễ nhầm (0/O, 1/I/L) vì khách
/// đọc/ghi lại mã. Tính duy nhất do UNIQUE index quyết định; nơi gọi kiểm trùng trước khi lưu.
/// </summary>
public static class ReferenceCodeGenerator
{
    public const string Alphabet = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";
    public const int SuffixLength = 6;

    public static string Generate(DateTime nowUtc)
    {
        Span<char> suffix = stackalloc char[SuffixLength];
        for (var i = 0; i < SuffixLength; i++)
        {
            suffix[i] = Alphabet[RandomNumberGenerator.GetInt32(Alphabet.Length)];
        }

        return $"LD-{nowUtc:yyMM}-{new string(suffix)}";
    }
}