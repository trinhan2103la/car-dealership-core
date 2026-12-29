using System;
using System.Collections.Generic;
using System.Linq;
using CarDealership.CoreService.Auth;
using CarDealership.CoreService.Middleware;
using Microsoft.Extensions.Configuration;

namespace CarDealership.CoreService.Startup;

/// <summary>Passphrase cho IStringEncryptionService của ABP, chỉ từ biến môi trường.</summary>
public static class StringEncryptionOptions
{
    public const string VariableName = "STRING_ENCRYPTION_PASSPHRASE";
    public const string ConfigPath = "StringEncryption:DefaultPassPhrase";
    public const int MinLength = 16;
}

/// <summary>
/// Thiếu biến môi trường bắt buộc thì thoát mã khác 0 TRƯỚC khi nhận request và log TÊN biến, KHÔNG BAO GIỜ log giá trị.
/// Thêm biến bắt buộc mới bằng cách thêm một dòng vào <see cref="Find"/>.
/// </summary>
public static class RequiredConfiguration
{
    /// <summary>Danh sách vấn đề dạng "TÊN_BIẾN: lý do" (không chứa giá trị). Rỗng nghĩa là hợp lệ.</summary>
    public static IReadOnlyList<string> Find(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        var problems = new List<string>();

        var edgeKey = configuration[EdgeKeyOptions.VariableName];
        if (string.IsNullOrWhiteSpace(edgeKey))
        {
            problems.Add($"{EdgeKeyOptions.VariableName}: thiếu hoặc rỗng");
        }
        else if (edgeKey.Length < EdgeKeyOptions.MinLength)
        {
            problems.Add($"{EdgeKeyOptions.VariableName}: ngắn hơn {EdgeKeyOptions.MinLength} ký tự");
        }

        // Chỉ nêu lý do, KHÔNG in nội dung khóa.
        using (var key = ServiceCredentialKey.TryParse(configuration[ServiceCredential.PublicKeyVariable], out var keyProblem))
        {
            if (key is null)
            {
                problems.Add($"{ServiceCredential.PublicKeyVariable}: {keyProblem}");
            }
        }

        var passphrase = configuration[StringEncryptionOptions.VariableName]
                         ?? configuration[StringEncryptionOptions.ConfigPath];
        if (string.IsNullOrWhiteSpace(passphrase))
        {
            problems.Add($"{StringEncryptionOptions.VariableName}: thiếu hoặc rỗng");
        }
        else if (passphrase.Length < StringEncryptionOptions.MinLength)
        {
            problems.Add($"{StringEncryptionOptions.VariableName}: ngắn hơn {StringEncryptionOptions.MinLength} ký tự");
        }

        return problems;
    }

    /// <exception cref="InvalidOperationException">Thông báo chỉ gồm tên biến và lý do.</exception>
    public static void EnsureValid(IConfiguration configuration)
    {
        var problems = Find(configuration);
        if (problems.Any())
        {
            throw new InvalidOperationException(
                "Khởi động dừng: thiếu hoặc sai biến môi trường bắt buộc: " + string.Join("; ", problems));
        }
    }
}
