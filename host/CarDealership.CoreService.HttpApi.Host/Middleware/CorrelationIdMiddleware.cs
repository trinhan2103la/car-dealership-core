using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Serilog.Context;

namespace CarDealership.CoreService.Middleware;

/// <summary>Nhận <c>X-Correlation-Id</c> hợp lệ (^[A-Za-z0-9_-]{1,128}$) hoặc sinh mới (tránh log injection), đẩy vào LogContext và response header. Đặt ĐẦU pipeline.</summary>
public class CorrelationIdMiddleware
{
    public const string HeaderName = "X-Correlation-Id";
    private static readonly Regex Valid = new(@"^[A-Za-z0-9_-]{1,128}$", RegexOptions.Compiled);

    private readonly RequestDelegate _next;

    public CorrelationIdMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        var incoming = context.Request.Headers[HeaderName].ToString();
        var correlationId = (!string.IsNullOrEmpty(incoming) && Valid.IsMatch(incoming))
            ? incoming
            : GenerateId();

        // Middleware sau đọc lại để ghi vào ProblemDetails.
        context.Items[HeaderName] = correlationId;

        // Trả lại cho client trước khi response bắt đầu gửi.
        context.Response.OnStarting(() =>
        {
            context.Response.Headers[HeaderName] = correlationId;
            return Task.CompletedTask;
        });

        // Đẩy vào ICorrelationIdProvider của ABP cho security log/audit (middleware này thay UseCorrelationId của ABP).
        // Host tối giản trong test không có ABP thì bỏ qua.
        var abpProvider = context.RequestServices.GetService<Volo.Abp.Tracing.ICorrelationIdProvider>();
        using var abpScope = abpProvider?.Change(correlationId);

        using (LogContext.PushProperty("Correlation_Id", correlationId))
        {
            await _next(context);
        }
    }

    private static string GenerateId()
    {
        // 32 ký tự hex hợp lệ với regex.
        return System.Guid.NewGuid().ToString("N");
    }
}
