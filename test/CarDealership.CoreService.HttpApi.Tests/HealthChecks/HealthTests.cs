using System.Net;
using System.Threading.Tasks;
using Shouldly;
using Xunit;

namespace CarDealership.CoreService.HealthChecks.Tests;

/// <summary>
/// Hợp đồng health endpoint: /health/live trả 200 body rỗng, KHÔNG phụ thuộc DB (UseHealthChecks đặt TRƯỚC UseAbpRequestLocalization()).
/// /health/ready cần Postgres thật: DB chết thì localization middleware khiến 500 chứ không 503, nên happy-path 200 chỉ chạy khi có DB; case 503 cần Testcontainers.
/// </summary>
public class HealthTests : IClassFixture<CoreServiceWebApplicationFactory>
{
    private readonly CoreServiceWebApplicationFactory _factory;

    public HealthTests(CoreServiceWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Live_returns_200_with_empty_body_without_db()
    {
        var client = _factory.CreateClient();

        var res = await client.GetAsync("/health/live");

        res.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await res.Content.ReadAsStringAsync();
        body.ShouldBeNullOrEmpty();
    }

    [Fact]
    public async Task Ready_returns_200_when_db_available()
    {
        // xUnit 2.x không có Assert.SkipUnless; không có DB thì bỏ qua (no-op).
        if (!DbProbe.IsMigratedDatabaseAvailable())
        {
            return;
        }

        var client = _factory.CreateClient();

        var res = await client.GetAsync("/health/ready");

        res.StatusCode.ShouldBe(HttpStatusCode.OK);
    }
}
