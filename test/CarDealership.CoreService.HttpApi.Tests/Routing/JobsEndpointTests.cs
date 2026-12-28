using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace CarDealership.CoreService.Routing;

/// <summary>
/// Task 8.17 (Req 19.1, 19.12, 28.12; ADR-004, ADR-009): <c>/api/jobs/analytics-*</c> chỉ nhận JWT <c>scope=jobs</c>.
/// Phần metadata của endpoint không cần DB; phần đi qua pipeline HTTP thật cần PostgreSQL đã migrate (DbProbe).
/// </summary>
public class JobsEndpointTests : IClassFixture<CoreServiceWebApplicationFactory>
{
    private static readonly string[] JobRoutes = { "/api/jobs/analytics-aggregate", "/api/jobs/analytics-retention" };

    private readonly CoreServiceWebApplicationFactory _factory;

    public JobsEndpointTests(CoreServiceWebApplicationFactory factory)
    {
        _factory = factory;
    }

    private HttpClient ClientWithScope(string? scope)
    {
        var client = _factory.CreateClient();
        if (scope is not null)
        {
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TestServiceJwt.Create(scope));
        }

        return client;
    }

    [Fact]
    public void Job_endpoints_are_POST_only_and_bound_to_the_ServiceJobs_policy()
    {
        _ = _factory.Server;
        var endpoints = _factory.Services.GetRequiredService<IEnumerable<EndpointDataSource>>()
            .SelectMany(s => s.Endpoints)
            .OfType<RouteEndpoint>()
            .Where(e => JobRoutes.Contains("/" + e.RoutePattern.RawText!.TrimStart('/'), StringComparer.OrdinalIgnoreCase))
            .ToList();

        endpoints.Count.ShouldBe(JobRoutes.Length);
        foreach (var endpoint in endpoints)
        {
            endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()!.HttpMethods.ShouldBe(new[] { "POST" });
            endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>().Select(a => a.Policy).ShouldContain("ServiceJobs");
        }
    }

    [Theory]
    [InlineData("/api/jobs/analytics-aggregate")]
    [InlineData("/api/jobs/analytics-retention")]
    public async Task A_bff_scope_token_is_forbidden_and_a_missing_or_forged_token_never_runs_the_job(string path)
    {
        if (!DbProbe.IsMigratedDatabaseAvailable())
        {
            return;
        }

        (await ClientWithScope("bff").PostAsync(path, null)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        // Không có token: host thật trả 403 (không có challenge); điều bắt buộc là KHÔNG bao giờ chạy job.
        (await ClientWithScope(null).PostAsync(path, null)).StatusCode.ShouldBeOneOf(HttpStatusCode.Unauthorized, HttpStatusCode.Forbidden);

        // Token scope=jobs không có chữ ký (kẻ tấn công tự dựng) bị từ chối ở bước xác thực.
        var forged = _factory.CreateClient();
        forged.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer", TestServiceJwt.CreateUnsigned(TestServiceJwt.ValidPayload("jobs", DateTime.UtcNow.AddSeconds(-2))));
        (await forged.PostAsync(path, null)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        // Sai Edge key: 404 rỗng trước cả khi parse JWT.
        var noEdge = ClientWithScope("jobs");
        noEdge.DefaultRequestHeaders.Remove("X-Edge-Key");
        (await noEdge.PostAsync(path, null)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task A_jobs_scope_token_runs_the_aggregation_and_the_retention()
    {
        if (!DbProbe.IsMigratedDatabaseAvailable())
        {
            return;
        }

        var aggregate = await ClientWithScope("jobs").PostAsync("/api/jobs/analytics-aggregate", null);
        aggregate.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var aggregateBody = JsonDocument.Parse(await aggregate.Content.ReadAsStringAsync());
        aggregateBody.RootElement.GetProperty("skipped").GetBoolean().ShouldBeFalse();
        aggregateBody.RootElement.GetProperty("daysFailed").GetInt32().ShouldBe(0);

        var retention = await ClientWithScope("jobs").PostAsync("/api/jobs/analytics-retention", null);
        retention.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var retentionBody = JsonDocument.Parse(await retention.Content.ReadAsStringAsync());
        retentionBody.RootElement.GetProperty("skipped").GetBoolean().ShouldBeFalse();
    }

    [Fact]
    public async Task A_jobs_scope_token_cannot_call_business_endpoints()
    {
        if (!DbProbe.IsMigratedDatabaseAvailable())
        {
            return;
        }

        (await ClientWithScope("jobs").GetAsync("/api/catalog/public/brands")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }
}
