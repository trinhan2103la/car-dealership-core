using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using CarDealership.CoreService.Showrooms;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Shouldly;
using Volo.Abp.AspNetCore.ExceptionHandling;
using Volo.Abp.Http;
using Xunit;

namespace CarDealership.CoreService.Routing;

/// <summary>
/// Showrooms, Showroom_Scope và Website_Setting qua pipeline HTTP THẬT (Edge key → JWT → AdminPrincipalMiddleware →
/// [Authorize(permission)] → ánh xạ mã lỗi). Cần PostgreSQL đã migrate (DbProbe). Phần đăng nhập thật chỉ chạy khi có
/// SEED_SUPERADMIN_EMAIL/PASSWORD của DB đó. Phần hình dạng lỗi và ánh xạ mã → HTTP không cần DB.
/// </summary>
public class ShowroomEndpointTests : IClassFixture<CoreServiceWebApplicationFactory>
{
    private readonly CoreServiceWebApplicationFactory _factory;

    public ShowroomEndpointTests(CoreServiceWebApplicationFactory factory)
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

    private static readonly string[] Days = { "monday", "tuesday", "wednesday", "thursday", "friday", "saturday", "sunday" };

    private static object ShowroomBody(string name, Func<int, object>? day = null) => new
    {
        name,
        address = "123 Xuân Thủy",
        province = "Hà Nội",
        phone = "0912 345 678",
        email = "a@example.com",
        openingHours = Days.Select((d, i) => day?.Invoke(i) ?? new { day = d, closed = false, open = "08:00", close = "17:30" }).ToArray(),
    };

    // ---------------------------------------------------------------- không cần DB

    [Fact]
    public void Showroom_error_codes_map_to_409_and_422()
    {
        _ = _factory.Server;
        var map = _factory.Services.GetRequiredService<IOptions<AbpExceptionHttpStatusCodeOptions>>().Value.ErrorCodeToHttpStatusCodeMappings;

        map[ShowroomErrorCodes.Duplicate].ShouldBe(HttpStatusCode.Conflict);
        map[ShowroomErrorCodes.HasUpcomingTestDrives].ShouldBe(HttpStatusCode.UnprocessableEntity);
        map[ShowroomErrorCodes.ScopeUserNotSalesStaff].ShouldBe(HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public void Showroom_errors_carry_field_and_upcoming_count_in_error_data()
    {
        _ = _factory.Server;
        var converter = _factory.Services.GetRequiredService<IExceptionToErrorInfoConverter>();

        JsonElement Error(Exception e) => JsonDocument.Parse(JsonSerializer.Serialize(
            new RemoteServiceErrorResponse(converter.Convert(e)), new JsonSerializerOptions(JsonSerializerDefaults.Web))).RootElement.GetProperty("error");

        var duplicate = Error(ShowroomExceptions.Duplicate("name"));
        duplicate.GetProperty("code").GetString().ShouldBe(ShowroomErrorCodes.Duplicate);
        duplicate.GetProperty("data").GetProperty("field").GetString().ShouldBe("name");

        var blocked = Error(ShowroomExceptions.HasUpcomingTestDrives(4));
        blocked.GetProperty("data").GetProperty("upcomingTestDriveCount").GetInt32().ShouldBe(4);
    }

    // ---------------------------------------------------------------- pipeline thật, cần DB

    [Fact]
    public async Task Public_showrooms_and_public_settings_need_no_admin_session()
    {
        if (!DbProbe.IsMigratedDatabaseAvailable())
        {
            return;
        }

        var client = ClientWithIdentity(null, null);

        var showrooms = await client.GetAsync("/api/showrooms/public");
        showrooms.StatusCode.ShouldBe(HttpStatusCode.OK);
        JsonDocument.Parse(await showrooms.Content.ReadAsStringAsync()).RootElement.ValueKind.ShouldBe(JsonValueKind.Array);

        var settings = await client.GetAsync("/api/settings/site/public");
        settings.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await settings.Content.ReadAsStringAsync();
        body.ShouldNotContain("contactEmail");
        JsonDocument.Parse(body).RootElement.TryGetProperty("banners", out _).ShouldBeTrue();
    }

    [Theory]
    [InlineData("GET", "/api/showrooms")]
    [InlineData("POST", "/api/showrooms")]
    [InlineData("GET", "/api/settings/site")]
    [InlineData("PUT", "/api/settings/site")]
    [InlineData("GET", "/api/app/admin-users/00000000-0000-0000-0000-000000000001/showrooms")]
    [InlineData("PUT", "/api/app/admin-users/00000000-0000-0000-0000-000000000001/showrooms")]
    public async Task Admin_endpoints_without_admin_identity_are_forbidden(string method, string url)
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

        // Service JWT hợp lệ nhưng không có Admin_User: ABP từ chối theo Permission (không chạm dữ liệu).
        res.StatusCode.ShouldBeOneOf(HttpStatusCode.Unauthorized, HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Admin_endpoint_with_an_unknown_session_is_401_before_reaching_the_controller()
    {
        if (!DbProbe.IsMigratedDatabaseAvailable())
        {
            return;
        }

        var res = await ClientWithIdentity(Guid.NewGuid(), Guid.NewGuid()).GetAsync("/api/showrooms");

        res.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Super_admin_session_runs_the_p3_flow_with_the_right_status_codes()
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
        var userId = loginBody.RootElement.GetProperty("userId").GetGuid();
        var sessionId = loginBody.RootElement.GetProperty("sessionId").GetGuid();
        var admin = ClientWithIdentity(userId, sessionId);
        var suffix = Guid.NewGuid().ToString("N")[..8];

        // Tạo: 200, số điện thoại đã chuẩn hóa, đủ 7 ngày.
        var create = await admin.PostAsJsonAsync("/api/showrooms", ShowroomBody($"Showroom {suffix}"));
        create.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var created = JsonDocument.Parse(await create.Content.ReadAsStringAsync());
        var id = created.RootElement.GetProperty("id").GetGuid();
        created.RootElement.GetProperty("phone").GetString().ShouldBe("+84912345678");
        created.RootElement.GetProperty("openingHours").GetArrayLength().ShouldBe(7);

        // Trùng tên khác hoa thường: 409 kèm field.
        var duplicate = await admin.PostAsJsonAsync("/api/showrooms", ShowroomBody($"SHOWROOM {suffix}"));
        duplicate.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await duplicate.Content.ReadAsStringAsync()).ShouldContain("\"field\":\"name\"");

        // Giờ mở cửa sai: 400 liệt kê đúng ngày lỗi.
        var invalid = await admin.PostAsJsonAsync("/api/showrooms", ShowroomBody($"Sai {suffix}", i =>
            i == 1 ? new { day = "tuesday", closed = false, open = "09:00", close = "09:00" } : new { day = Days[i], closed = false, open = "08:00", close = "17:00" }));
        invalid.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await invalid.Content.ReadAsStringAsync()).ShouldContain("openingHours.tuesday");

        // Không tồn tại: 404. Public chỉ có Active.
        (await admin.GetAsync($"/api/showrooms/{Guid.NewGuid()}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await admin.GetAsync("/api/showrooms/public")).StatusCode.ShouldBe(HttpStatusCode.OK);

        // Chuyển Inactive (MVP chưa có lịch lái thử): 200, rồi public không còn thấy.
        var inactive = await admin.PostAsJsonAsync($"/api/showrooms/{id}/status", new { status = "Inactive" });
        inactive.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await (await admin.GetAsync("/api/showrooms/public")).Content.ReadAsStringAsync()).ShouldNotContain(id.ToString());

        // Showroom_Scope: SuperAdmin không phải SalesStaff → 422; tập rỗng → 400.
        var notSales = await admin.PutAsJsonAsync($"/api/app/admin-users/{userId}/showrooms", new { showroomIds = new[] { id } });
        notSales.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await admin.PutAsJsonAsync($"/api/app/admin-users/{userId}/showrooms", new { showroomIds = Array.Empty<Guid>() }))
            .StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await admin.PutAsJsonAsync($"/api/app/admin-users/{Guid.NewGuid()}/showrooms", new { showroomIds = new[] { id } }))
            .StatusCode.ShouldBe(HttpStatusCode.NotFound);

        // Website_Setting: khóa lạ → 400 (toàn bộ hoặc không gì); hợp lệ → 200; bản công khai không có khóa ẩn.
        var unknown = await admin.PutAsJsonAsync("/api/settings/site", new { values = new { homeTitle = "X", theme = "dark" } });
        unknown.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await unknown.Content.ReadAsStringAsync()).ShouldContain("theme");

        var saved = await admin.PutAsJsonAsync("/api/settings/site", new
        {
            values = new { homeTitle = $"Trang {suffix}", hotline = "0912345678", contactEmail = $"secret-{suffix}@example.com" },
        });
        saved.StatusCode.ShouldBe(HttpStatusCode.OK);
        var publicBody = await (await admin.GetAsync("/api/settings/site/public")).Content.ReadAsStringAsync();
        publicBody.ShouldContain($"Trang {suffix}");
        publicBody.ShouldContain("+84912345678");
        publicBody.ShouldNotContain("contactEmail");
        publicBody.ShouldNotContain($"secret-{suffix}");
        (await (await admin.GetAsync("/api/settings/site")).Content.ReadAsStringAsync()).ShouldContain($"secret-{suffix}@example.com");
    }
}