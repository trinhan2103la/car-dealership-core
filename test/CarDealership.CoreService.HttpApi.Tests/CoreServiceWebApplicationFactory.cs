using System.Net.Http;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace CarDealership.CoreService;

/// <summary>
/// Dựng CoreService Host trong bộ nhớ để kiểm route và health, dùng connection string trong appsettings hoặc ConnectionStrings__Default.
/// /health/live luôn 200 (không chạm DB); endpoint cần DB chỉ đúng khi có Postgres đã migrate, test tự bỏ qua qua DbProbe (trên CI REQUIRE_DB_TESTS=true thì thành lỗi).
/// Client mặc định đã kèm X-Edge-Key hợp lệ; test muốn thử "không có khóa" thì xóa header khỏi client.
/// </summary>
public class CoreServiceWebApplicationFactory : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        EdgeKeyTesting.UseKey(builder, EdgeKeyTesting.Key);
    }

    protected override void ConfigureClient(HttpClient client)
    {
        base.ConfigureClient(client);
        EdgeKeyTesting.AddDefaultHeader(client);
    }
}