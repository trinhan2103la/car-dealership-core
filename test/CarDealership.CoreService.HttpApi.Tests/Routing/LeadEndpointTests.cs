using System;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using CarDealership.CoreService.Leads;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Shouldly;
using Volo.Abp.AspNetCore.ExceptionHandling;
using Xunit;
namespace CarDealership.CoreService.Routing;
/// <summary>
/// Leads và lịch lái thử qua pipeline HTTP THẬT (Req 5, 12, 13): ánh xạ mã lỗi, POST công khai không cần Admin_User, endpoint
/// quản trị cần Admin_User, luồng SuperAdmin 200/400/404/409/422. Cần PostgreSQL đã migrate (DbProbe); luồng đăng nhập chỉ chạy
/// khi có SEED_SUPERADMIN_EMAIL/PASSWORD.
/// </summary>
public class LeadEndpointTests : IClassFixture<CoreServiceWebApplicationFactory>
{
    private readonly CoreServiceWebApplicationFactory _factory;
    public LeadEndpointTests(CoreServiceWebApplicationFactory factory)
    {
        _factory = factory;
    }
    private HttpClient ClientWithIdentity(Guid? sub, Guid? sid)
    {
        var payload = TestServiceJwt.ValidPayload(now: DateTime.UtcNow.AddSeconds(-2));
        if (sub is not null && sid is not null)
        {
            payload["sub"] = sub.ToString()!;
            payload["sid"] = sid.ToString()!;
        }
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TestServiceJwt.Create(payload));
        return client;
    }
    private static string Phone() => "09" + Random.Shared.Next(10_000_000, 99_999_999);
    [Fact]
    public void Lead_error_codes_map_to_422()
    {
        _ = _factory.Server;
        var map = _factory.Services.GetRequiredService<IOptions<AbpExceptionHttpStatusCodeOptions>>().Value.ErrorCodeToHttpStatusCodeMappings;
        map[LeadErrorCodes.InvalidTransition].ShouldBe(HttpStatusCode.UnprocessableEntity);
        map[LeadErrorCodes.TestDriveRule].ShouldBe(HttpStatusCode.UnprocessableEntity);
    }
    [Fact]
    public async Task Public_submit_needs_no_admin_identity_and_reports_each_invalid_field()
    {
        if (!DbProbe.IsMigratedDatabaseAvailable())
        {
            return;
        }
        var client = ClientWithIdentity(null, null);
        var ok = await client.PostAsJsonAsync("/api/leads/public", new { type = "Consultation", fullName = "Nguyễn An", phone = Phone(), consent = true });
        ok.StatusCode.ShouldBe(HttpStatusCode.OK);
        JsonDocument.Parse(await ok.Content.ReadAsStringAsync()).RootElement.GetProperty("referenceCode").GetString()!.ShouldStartWith("LD-");
        var bad = await client.PostAsJsonAsync("/api/leads/public", new { type = "Consultation", fullName = "A", phone = "1", consent = false });
        bad.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var body = await bad.Content.ReadAsStringAsync();
        body.ShouldContain("fullName");
        body.ShouldContain("phone");
        body.ShouldContain("consent");
    }
    [Theory]
    [InlineData("GET", "/api/leads")]
    [InlineData("GET", "/api/leads/00000000-0000-0000-0000-000000000001")]
    [InlineData("POST", "/api/leads/00000000-0000-0000-0000-000000000001/transitions")]
    [InlineData("POST", "/api/leads/00000000-0000-0000-0000-000000000001/notes")]
    [InlineData("GET", "/api/leads/test-drives")]
    [InlineData("POST", "/api/leads/test-drives/00000000-0000-0000-0000-000000000001/transitions")]
    public async Task Admin_lead_endpoints_without_admin_identity_are_forbidden(string method, string url)
    {
        if (!DbProbe.IsMigratedDatabaseAvailable())
        {
            return;
        }
        var request = new HttpRequestMessage(new HttpMethod(method), url);
        if (method != "GET")
        {
            request.Content = JsonContent.Create(new { });
        }
        var res = await ClientWithIdentity(null, null).SendAsync(request);
        res.StatusCode.ShouldBeOneOf(HttpStatusCode.Unauthorized, HttpStatusCode.Forbidden);
    }
    [Fact]
    public async Task Super_admin_runs_the_lead_flow_with_the_right_status_codes()
    {
        var email = Environment.GetEnvironmentVariable("SEED_SUPERADMIN_EMAIL");
        var password = Environment.GetEnvironmentVariable("SEED_SUPERADMIN_PASSWORD");
        if (string.IsNullOrEmpty(email) || string.IsNullOrEmpty(password) || !DbProbe.IsMigratedDatabaseAvailable())
        {
            return;
        }
        var login = await ClientWithIdentity(null, null).PostAsJsonAsync("/api/app/auth/sessions", new { email, password });
        login.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var loginBody = JsonDocument.Parse(await login.Content.ReadAsStringAsync());
        var admin = ClientWithIdentity(loginBody.RootElement.GetProperty("userId").GetGuid(), loginBody.RootElement.GetProperty("sessionId").GetGuid());
        var submit = await admin.PostAsJsonAsync("/api/leads/public", new { type = "Consultation", fullName = "Lê Chi", phone = Phone(), email = "chi@example.com", consent = true });
        var code = JsonDocument.Parse(await submit.Content.ReadAsStringAsync()).RootElement.GetProperty("referenceCode").GetString();
        var list = await admin.GetAsync("/api/leads?type=Consultation&pageSize=50");
        list.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var listBody = JsonDocument.Parse(await list.Content.ReadAsStringAsync());
        Guid id = default;
        foreach (var item in listBody.RootElement.GetProperty("items").EnumerateArray())
        {
            if (item.GetProperty("referenceCode").GetString() == code)
            {
                id = item.GetProperty("id").GetGuid();
                item.GetProperty("emailMasked").GetString().ShouldBe("c***@example.com");
            }
        }
        id.ShouldNotBe(Guid.Empty);
        (await admin.GetAsync("/api/leads?pageSize=51")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await admin.GetAsync($"/api/leads/{Guid.NewGuid()}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        using var detail = JsonDocument.Parse(await (await admin.GetAsync($"/api/leads/{id}")).Content.ReadAsStringAsync());
        detail.RootElement.GetProperty("email").GetString().ShouldBe("chi@example.com");
        var stamp = detail.RootElement.GetProperty("concurrencyStamp").GetString();
        var invalid = await admin.PostAsJsonAsync($"/api/leads/{id}/transitions", new { to = "Completed" });
        invalid.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await invalid.Content.ReadAsStringAsync()).ShouldContain(LeadErrorCodes.InvalidTransition);
        (await admin.PostAsJsonAsync($"/api/leads/{id}/transitions", new { to = "Closed", reason = "x" })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await admin.PostAsJsonAsync($"/api/leads/{id}/transitions", new { to = "Contacted", concurrencyStamp = stamp })).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await admin.PostAsJsonAsync($"/api/leads/{id}/transitions", new { to = "Closed", reason = "Đã mua xe", concurrencyStamp = stamp }))
            .StatusCode.ShouldBe(HttpStatusCode.Conflict);
        var note = await admin.PostAsJsonAsync($"/api/leads/{id}/notes", new { note = "Gọi lại sau" });
        note.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await note.Content.ReadAsStringAsync()).ShouldContain("Gọi lại sau");
        (await admin.PostAsJsonAsync($"/api/leads/{id}/notes", new { note = " " })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        // Lead tư vấn không đi qua máy trạng thái lái thử.
        (await admin.PostAsJsonAsync($"/api/leads/test-drives/{id}/transitions", new { to = "Confirmed" })).StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await admin.GetAsync("/api/leads/test-drives")).StatusCode.ShouldBe(HttpStatusCode.OK);
    }
}
