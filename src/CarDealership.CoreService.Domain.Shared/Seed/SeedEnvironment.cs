using System;
using System.Linq;

namespace CarDealership.CoreService.Seed;

/// <summary>
/// Môi trường seed Demo_Data (Req 25): biến <c>SEED_ENVIRONMENT</c> là <c>dev</c>, <c>demo</c> hoặc <c>prod</c>.
/// Chỉ <c>dev</c> và <c>demo</c> tạo dữ liệu; <c>prod</c> hoặc thiếu biến thì bỏ qua; giá trị lạ thì lỗi to (không đoán).
/// Dùng chung cho seed Showrooms và Settings (Catalog có bản riêng cùng quy tắc).
/// </summary>
public static class SeedEnvironment
{
    public const string Variable = "SEED_ENVIRONMENT";
    public const string DataPathVariable = "SEED_DEMO_PATH";

    public const string Dev = "dev";
    public const string Demo = "demo";
    public const string Prod = "prod";

    private static readonly string[] Known = { Dev, Demo, Prod };

    /// <summary>
    /// Trả môi trường đã chuẩn hóa nếu cần seed (<c>dev</c>/<c>demo</c>); null nếu bỏ qua (thiếu biến hoặc <c>prod</c>).
    /// Ném <see cref="InvalidOperationException"/> với giá trị lạ.
    /// </summary>
    public static string? ResolveSeeding(string? environment)
    {
        var value = environment?.Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(value))
        {
            return null;
        }

        if (!Known.Contains(value))
        {
            throw new InvalidOperationException($"{Variable} phải là dev, demo hoặc prod.");
        }

        return value == Prod ? null : value;
    }
}