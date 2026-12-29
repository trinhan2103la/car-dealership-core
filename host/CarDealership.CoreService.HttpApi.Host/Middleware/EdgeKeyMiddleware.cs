using System;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CarDealership.CoreService.Middleware;

/// <summary>Edge key: lớp phòng thủ thứ hai, lấy từ biến môi trường <see cref="VariableName"/> (32 byte ngẫu nhiên, không nằm trong mã nguồn).</summary>
public class EdgeKeyOptions
{
    public const string VariableName = "EDGE_KEY";
    public const int MinLength = 32;

    public string? Key { get; set; }
}

/// <summary>
/// Middleware ĐẦU TIÊN sau Correlation_Id. Thiếu/sai <c>X-Edge-Key</c> → 404 rỗng (giống route không tồn tại); chỉ <c>GET /health/live</c> được miễn.
/// So sánh thời gian hằng (SHA-256 hai phía + <see cref="CryptographicOperations.FixedTimeEquals"/>); log cảnh báo mỗi lần từ chối, KHÔNG log giá trị header.
/// </summary>
public class EdgeKeyMiddleware
{
    public const string HeaderName = "X-Edge-Key";
    public const string LivePath = "/health/live";

    private readonly RequestDelegate _next;
    private readonly ILogger<EdgeKeyMiddleware> _logger;
    private readonly byte[]? _expectedHash;

    public EdgeKeyMiddleware(RequestDelegate next, IOptions<EdgeKeyOptions> options, ILogger<EdgeKeyMiddleware> logger)
    {
        _next = next;
        _logger = logger;

        var key = options.Value.Key;
        _expectedHash = string.IsNullOrEmpty(key) ? null : Hash(key);
    }

    public async Task InvokeAsync(HttpContext context)
    {
        if (IsExemptLive(context.Request))
        {
            await _next(context);
            return;
        }

        var reason = Check(context.Request);
        if (reason is null)
        {
            await _next(context);
            return;
        }

        _logger.LogWarning(
            "Edge key bị từ chối: {Reason}. {Method} {Path}",
            reason,
            context.Request.Method,
            Truncate(context.Request.Path.Value));

        context.Response.StatusCode = StatusCodes.Status404NotFound;
        context.Response.ContentLength = 0;
    }

    /// <summary>Đúng GET + đúng path /health/live (phân biệt hoa thường, không chấp nhận phần đuôi).</summary>
    internal static bool IsExemptLive(HttpRequest request) =>
        HttpMethods.IsGet(request.Method) && string.Equals(request.Path.Value, LivePath, StringComparison.Ordinal);

    /// <returns>null nếu hợp lệ; ngược lại mã lý do (chỉ để log).</returns>
    private string? Check(HttpRequest request)
    {
        if (_expectedHash is null)
        {
            return "ServerKeyNotConfigured";
        }

        var values = request.Headers[HeaderName];
        if (values.Count == 0)
        {
            return "Missing";
        }

        if (values.Count > 1)
        {
            return "MultipleValues";
        }

        var presented = values[0];
        if (string.IsNullOrEmpty(presented))
        {
            return "Missing";
        }

        return CryptographicOperations.FixedTimeEquals(Hash(presented), _expectedHash) ? null : "Invalid";
    }

    private static byte[] Hash(string value) => SHA256.HashData(Encoding.UTF8.GetBytes(value));

    private static string Truncate(string? value) =>
        string.IsNullOrEmpty(value) ? "/" : value.Length <= 200 ? value : value[..200];
}
