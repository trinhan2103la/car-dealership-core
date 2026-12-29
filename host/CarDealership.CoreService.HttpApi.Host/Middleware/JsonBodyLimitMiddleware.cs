using System;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;

namespace CarDealership.CoreService.Middleware;

/// <summary>
/// Giới hạn body 1 MiB (Req 21.10) cho request không phải multipart: Content-Length vượt thì 413 ngay; chunked thì đọc tối đa giới hạn + 1 byte.
/// Kestrel mặc định 30 MB nên đây là nơi duy nhất áp giới hạn 1 MiB; upload ảnh dùng <c>[RequestSizeLimit]</c> riêng.
/// </summary>
public class JsonBodyLimitMiddleware
{
    public const long LimitBytes = 1024 * 1024;

    private readonly RequestDelegate _next;

    public JsonBodyLimitMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        var request = context.Request;
        if (IsMultipart(request.ContentType) || !MayHaveBody(request))
        {
            await _next(context);
            return;
        }

        if (request.ContentLength is { } length)
        {
            if (length > LimitBytes)
            {
                await WriteTooLargeAsync(context);
                return;
            }
            await _next(context);
            return;
        }

        // Chunked: đọc có giới hạn vào bộ nhớ.
        var buffer = new MemoryStream();
        var chunk = new byte[16 * 1024];
        int read;
        while ((read = await request.Body.ReadAsync(chunk.AsMemory(), context.RequestAborted)) > 0)
        {
            if (buffer.Length + read > LimitBytes)
            {
                await WriteTooLargeAsync(context);
                return;
            }
            buffer.Write(chunk, 0, read);
        }
        buffer.Position = 0;
        request.Body = buffer;
        request.ContentLength = buffer.Length;
        await _next(context);
    }

    private static bool IsMultipart(string? contentType) =>
        contentType != null && contentType.StartsWith("multipart/", StringComparison.OrdinalIgnoreCase);

    private static bool MayHaveBody(HttpRequest request)
    {
        if (request.ContentLength is 0) return false;
        var feature = request.HttpContext.Features.Get<IHttpRequestBodyDetectionFeature>();
        return feature?.CanHaveBody ?? request.ContentLength is > 0;
    }

    private static async Task WriteTooLargeAsync(HttpContext context)
    {
        var correlationId = context.Items[CorrelationIdMiddleware.HeaderName] as string;
        context.Response.StatusCode = StatusCodes.Status413PayloadTooLarge;
        context.Response.ContentType = "application/problem+json";
        var problem = new
        {
            type = "https://cdp.example/errors/payload-too-large",
            title = "Nội dung yêu cầu quá lớn",
            status = StatusCodes.Status413PayloadTooLarge,
            code = "PayloadTooLarge",
            correlationId,
        };
        await context.Response.WriteAsync(JsonSerializer.Serialize(problem));
    }
}
