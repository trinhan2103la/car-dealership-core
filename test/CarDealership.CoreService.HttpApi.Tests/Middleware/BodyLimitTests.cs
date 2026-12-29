using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Hosting;
using Shouldly;
using Xunit;

namespace CarDealership.CoreService.Middleware.Tests;

/// <summary>
/// Giới hạn body 1 MiB (Req 21.10, Ngày 240). Biên chính xác kiểm trên pipeline tối giản (TestServer, không DB);
/// ca 413 kiểm thêm trên host thật để chắc middleware đã được đăng ký đúng chỗ.
/// </summary>
public class BodyLimitTests : IClassFixture<CoreServiceWebApplicationFactory>
{
    private const int Limit = 1_048_576;
    private readonly CoreServiceWebApplicationFactory _factory;

    public BodyLimitTests(CoreServiceWebApplicationFactory factory)
    {
        _factory = factory;
    }

    /// <summary>Pipeline chỉ có Correlation_Id + giới hạn body; endpoint trả số byte đã đọc được.</summary>
    private static async Task<IHost> StartMinimalHostAsync()
    {
        return await new HostBuilder()
            .ConfigureWebHost(web => web
                .UseTestServer()
                .Configure(app =>
                {
                    app.UseMiddleware<CorrelationIdMiddleware>();
                    app.UseMiddleware<JsonBodyLimitMiddleware>();
                    app.Run(async ctx =>
                    {
                        using var ms = new MemoryStream();
                        await ctx.Request.Body.CopyToAsync(ms);
                        await ctx.Response.WriteAsync(ms.Length.ToString());
                    });
                }))
            .StartAsync();
    }

    private static string JsonOfSize(int bytes)
    {
        const string prefix = "{\"v\":\"";
        const string suffix = "\"}";
        return prefix + new string('x', bytes - prefix.Length - suffix.Length) + suffix;
    }

    private static ByteArrayContent JsonContent(int bytes)
    {
        var content = new ByteArrayContent(Encoding.ASCII.GetBytes(JsonOfSize(bytes)));
        content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        return content;
    }

    /// <summary>Body không có Content-Length (Transfer-Encoding: chunked).</summary>
    private sealed class ChunkedContent : HttpContent
    {
        private readonly byte[] _bytes;
        public ChunkedContent(int size)
        {
            _bytes = Encoding.ASCII.GetBytes(JsonOfSize(size));
            Headers.ContentType = new MediaTypeHeaderValue("application/json");
        }
        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) =>
            stream.WriteAsync(_bytes, 0, _bytes.Length);
        protected override bool TryComputeLength(out long length)
        {
            length = -1;
            return false;
        }
    }

    [Fact]
    public void Limit_is_exactly_one_mebibyte()
    {
        JsonBodyLimitMiddleware.LimitBytes.ShouldBe(Limit);
    }

    [Fact]
    public async Task Body_of_exactly_the_limit_is_accepted()
    {
        using var host = await StartMinimalHostAsync();
        var res = await host.GetTestClient().PostAsync("/", JsonContent(Limit));
        res.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await res.Content.ReadAsStringAsync()).ShouldBe(Limit.ToString());
    }

    [Fact]
    public async Task One_byte_over_the_limit_is_413_problem_details_with_correlation_id()
    {
        using var host = await StartMinimalHostAsync();
        var request = new HttpRequestMessage(HttpMethod.Post, "/") { Content = JsonContent(Limit + 1) };
        request.Headers.Add(CorrelationIdMiddleware.HeaderName, "body-limit-test");
        var res = await host.GetTestClient().SendAsync(request);

        res.StatusCode.ShouldBe(HttpStatusCode.RequestEntityTooLarge);
        res.Content.Headers.ContentType!.MediaType.ShouldBe("application/problem+json");
        using var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync());
        doc.RootElement.GetProperty("status").GetInt32().ShouldBe(413);
        doc.RootElement.GetProperty("code").GetString().ShouldBe("PayloadTooLarge");
        doc.RootElement.GetProperty("correlationId").GetString().ShouldBe("body-limit-test");
    }

    [Fact]
    public async Task Chunked_body_is_limited_too()
    {
        using var host = await StartMinimalHostAsync();
        var client = host.GetTestClient();

        var ok = await client.PostAsync("/", new ChunkedContent(Limit));
        ok.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await ok.Content.ReadAsStringAsync()).ShouldBe(Limit.ToString());

        var tooLarge = await client.PostAsync("/", new ChunkedContent(Limit + 1));
        tooLarge.StatusCode.ShouldBe(HttpStatusCode.RequestEntityTooLarge);
    }

    [Fact]
    public async Task Multipart_upload_of_4_mb_is_not_limited()
    {
        using var host = await StartMinimalHostAsync();
        var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(new byte[4 * 1024 * 1024]);
        file.Headers.ContentType = new MediaTypeHeaderValue("image/webp");
        form.Add(file, "lg", "lg.webp");

        var res = await host.GetTestClient().PostAsync("/", form);

        res.StatusCode.ShouldBe(HttpStatusCode.OK);
        long.Parse(await res.Content.ReadAsStringAsync()).ShouldBeGreaterThan(4 * 1024 * 1024);
    }

    [Fact]
    public async Task Host_returns_413_for_a_json_body_over_the_limit()
    {
        // Middleware đứng trước localization/routing nên ca này không cần DB.
        var res = await _factory.CreateClient().PostAsync("/api/app/auth/sessions", JsonContent(Limit + 1));
        res.StatusCode.ShouldBe(HttpStatusCode.RequestEntityTooLarge);
        res.Content.Headers.ContentType!.MediaType.ShouldBe("application/problem+json");
    }
}
