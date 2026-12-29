using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Threading.Tasks;
using Npgsql;
using Shouldly;
using Xunit;

namespace CarDealership.CoreService.Logging.Tests;

[CollectionDefinition(Name, DisableParallelization = true)]
public class ConsoleCaptureCollection
{
    public const string Name = "Console capture (không song song)";
}

/// <summary>
/// Ngày 241 (Req 21.12, 22.13): chạy các kịch bản sinh log trên host THẬT (gửi Lead có PII, đăng nhập sai, lỗi 500 do
/// exception ngoài MVC, request mang JWT/Edge key/cookie) rồi quét toàn bộ log Core_API; không được chứa PII, mật khẩu,
/// JWT, connection string.
///
/// Log host đi ra Serilog Console sink (CompactJsonFormatter, cùng cấu hình Program.cs); sink ghi qua <see cref="Console.Out"/>
/// mỗi event nên đổi <see cref="Console.SetOut"/> là bắt được mọi dòng. Chạy trong collection không song song vì Console là
/// trạng thái toàn cục. Cần PostgreSQL đã migrate (DbProbe); không có DB thì bỏ qua (CI: REQUIRE_DB_TESTS=true thì thành lỗi).
/// </summary>
[Collection(ConsoleCaptureCollection.Name)]
public class LogPiiTests
{
    private const string FullName = "Hoàng Thị PiiMarkerName";
    private const string Email = "pii.marker@example.com";
    private const string Message = "PiiMarkerMessage nội dung riêng tư";
    private const string Password = "PiiMarkerPassword!42";
    private const string Cookie = "cdp_rt=PiiMarkerRefreshCookie";

    private sealed class SynchronizedCapture : StringWriter
    {
        private readonly object _gate = new();
        public override Encoding Encoding => Encoding.UTF8;
        public override void Write(char value) { lock (_gate) base.Write(value); }
        public override void Write(string? value) { lock (_gate) base.Write(value); }
        public override void Write(char[] buffer, int index, int count) { lock (_gate) base.Write(buffer, index, count); }
        public override void WriteLine(string? value) { lock (_gate) base.WriteLine(value); }
        public string Snapshot() { lock (_gate) return ToString(); }
    }

    [Fact]
    public async Task Logs_contain_no_pii_password_jwt_or_connection_string()
    {
        if (!DbProbe.IsMigratedDatabaseAvailable())
        {
            return;
        }

        var phone = "09" + Random.Shared.Next(10_000_000, 99_999_999);
        var normalizedPhone = "+84" + phone[1..];
        var capture = new SynchronizedCapture();
        var originalOut = Console.Out;
        var originalError = Console.Error;
        Console.SetOut(capture);
        Console.SetError(capture);
        string logs;
        string jwt;
        try
        {
            await using var factory = new CoreServiceWebApplicationFactory();
            var client = factory.CreateClient();
            jwt = client.DefaultRequestHeaders.Authorization!.Parameter!;

            // 1. Lead hợp lệ có PII.
            var lead = await client.PostAsJsonAsync("/api/leads/public", new
            {
                type = "Consultation",
                fullName = FullName,
                phone,
                email = Email,
                message = Message,
                consent = true,
            });
            lead.StatusCode.ShouldBe(HttpStatusCode.OK);

            // 2. Lead sai dữ liệu (400) vẫn mang PII.
            var bad = await client.PostAsJsonAsync("/api/leads/public", new { type = "Consultation", fullName = FullName, phone = "1", email = Email });
            bad.StatusCode.ShouldBe(HttpStatusCode.BadRequest);

            // 3. Đăng nhập sai mật khẩu, kèm cookie và query nhạy cảm.
            var login = new HttpRequestMessage(HttpMethod.Post, $"/api/app/auth/sessions?password={Uri.EscapeDataString(Password)}")
            {
                Content = JsonContent.Create(new { email = Email, password = Password }),
            };
            login.Headers.Add("Cookie", Cookie);
            var loginRes = await client.SendAsync(login);
            ((int)loginRes.StatusCode).ShouldBeInRange(400, 499);

            // 4. JWT sai chữ ký trong Authorization (401) và token trong query.
            var forged = new HttpRequestMessage(HttpMethod.Get, $"/api/leads?token={jwt}");
            forged.Headers.Authorization = new AuthenticationHeaderValue("Bearer", jwt + "x");
            ((int)(await client.SendAsync(forged)).StatusCode).ShouldBeInRange(400, 499);

            // 5. Lỗi 500: route không tồn tại trong ABP nhưng lỗi DB thật (mật khẩu sai) qua health ready của host thứ hai.
            await using (var broken = new CoreServiceWebApplicationFactory().WithWebHostBuilder(b =>
                b.UseSetting("ConnectionStrings:Default", BrokenConnectionString())))
            {
                var ready = await broken.CreateClient().GetAsync("/health/ready");
                ((int)ready.StatusCode).ShouldBeGreaterThanOrEqualTo(500);
            }

            await Task.Delay(500); // Serilog Async sink xả hàng đợi.
            logs = capture.Snapshot();
        }
        finally
        {
            Console.SetOut(originalOut);
            Console.SetError(originalError);
        }

        // Chứng minh đã bắt được log thật (tránh xanh giả).
        logs.ShouldContain("Correlation_Id");
        logs.ShouldContain("/api/leads/public");
        logs.ShouldContain("/api/app/auth/sessions");

        foreach (var marker in new[]
                 {
                     FullName, "PiiMarker", Email, Message, phone, normalizedPhone, Password, Cookie, jwt,
                     EdgeKeyTesting.Key, "cdp_dev_pw", "PiiMarkerDbSecret",
                 })
        {
            logs.ShouldNotContain(marker, Case.Sensitive, $"log chứa \"{marker}\"");
        }
    }

    private static string BrokenConnectionString()
    {
        var current = Environment.GetEnvironmentVariable("ConnectionStrings__Default")
                      ?? "Host=localhost;Port=5432;Database=cdp;User ID=cdp;Password=cdp_dev_pw;";
        return new NpgsqlConnectionStringBuilder(current) { Password = "PiiMarkerDbSecret", Timeout = 3 }.ConnectionString;
    }
}
