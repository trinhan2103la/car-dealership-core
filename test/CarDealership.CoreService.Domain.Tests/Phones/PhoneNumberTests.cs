using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using CarDealership.CoreService.Phones;
using Shouldly;
using Xunit;

namespace CarDealership.CoreService.Phones;

/// <summary>
/// Task 4.3 (Req 11.1, 5.2). Đọc test vector JSON dùng chung với bản TypeScript ở P6
/// (<c>packages/contracts/test-vectors/phone.json</c> của repo web; file ở đây là bản sao y hệt).
/// </summary>
public class PhoneNumberTests
{
    public sealed record ValidCase(string Input, string Normalized);

    private static JsonElement Root()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Phones", "phone.json");
        return JsonDocument.Parse(File.ReadAllText(path)).RootElement.Clone();
    }

    public static IEnumerable<object[]> ValidVectors() =>
        Root().GetProperty("valid").EnumerateArray()
            .Select(e => new object[] { e.GetProperty("input").GetString()!, e.GetProperty("normalized").GetString()! });

    public static IEnumerable<object[]> InvalidVectors() =>
        Root().GetProperty("invalid").EnumerateArray().Select(e => new object[] { e.GetString()! });

    [Theory]
    [MemberData(nameof(ValidVectors))]
    public void Valid_vectors_normalize_to_plus84(string input, string expected)
    {
        PhoneNumber.TryNormalize(input, out var normalized).ShouldBeTrue();
        normalized.ShouldBe(expected);
        PhoneNumber.Normalize(input).ShouldBe(expected);
        PhoneNumber.IsValid(input).ShouldBeTrue();
    }

    [Theory]
    [MemberData(nameof(ValidVectors))]
    public void Normalize_is_idempotent(string input, string _)
    {
        var once = PhoneNumber.Normalize(input);

        PhoneNumber.Normalize(once).ShouldBe(once);
    }

    [Theory]
    [MemberData(nameof(InvalidVectors))]
    public void Invalid_vectors_are_rejected(string input)
    {
        PhoneNumber.TryNormalize(input, out var normalized).ShouldBeFalse();
        normalized.ShouldBe(string.Empty);
        PhoneNumber.IsValid(input).ShouldBeFalse();
        Should.Throw<FormatException>(() => PhoneNumber.Normalize(input));
    }

    [Fact]
    public void Null_is_rejected()
    {
        PhoneNumber.TryNormalize(null, out _).ShouldBeFalse();
        Should.Throw<FormatException>(() => PhoneNumber.Normalize(null));
    }

    [Fact]
    public void Vector_file_has_both_groups()
    {
        Root().GetProperty("valid").GetArrayLength().ShouldBeGreaterThan(10);
        Root().GetProperty("invalid").GetArrayLength().ShouldBeGreaterThan(10);
    }
}