using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CarDealership.CoreService.Leads;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Shouldly;
using Volo.Abp.Uow;
using Xunit;

namespace CarDealership.CoreService.Analytics;

/// <summary>Task 8.9 (Req 18.6, 18.7, 18.11): ingest event từ BFF vào <c>ana_events</c> + upsert <c>ana_drop_counters</c> trên PostgreSQL thật.</summary>
[Collection(CoreServiceTestConsts.CollectionDefinitionName)]
[Trait("Category", "Integration")]
public class AnalyticsIngestTests : LeadTestBase
{
    // T0 = 2026-12-01 03:00 UTC = 10:00 giờ VN.
    private static readonly DateOnly TodayVn = new(2026, 12, 1);

    private IAnalyticsIngestAppService Ingest => GetRequiredService<IAnalyticsIngestAppService>();

    private Task<IngestAnalyticsResultDto> IngestAsync(IngestAnalyticsInput input) =>
        AsPublicAsync(() => Ingest.IngestAsync(input));

    private static IngestEventInput PageView(Guid? visitor = null, DateTime? clientAtUtc = null, string path = "/") => new()
    {
        Type = "page_view", VisitorId = visitor ?? Guid.NewGuid(), Path = path, ReferrerDomain = "google.com", Device = "mobile",
        ClientAt = new DateTimeOffset(clientAtUtc ?? T0),
    };

    private static IngestEventInput CarView(Guid carModelId, DateTime? clientAtUtc = null) => new()
    {
        Type = "car_detail_view", VisitorId = Guid.NewGuid(), Path = "/xe/vios", CarModelId = carModelId, ReferrerDomain = string.Empty,
        Device = "desktop", ClientAt = new DateTimeOffset(clientAtUtc ?? T0),
    };

    private static SortedDictionary<string, long> Sorted(Dictionary<string, long> d) => new(d, StringComparer.Ordinal);

    private Task<List<AnalyticsEvent>> EventsAsync() => WithDbAsync(db => db.AnalyticsEvents.AsNoTracking().OrderBy(e => e.Id).ToListAsync());

    private async Task<SortedDictionary<string, long>> DropsAsync(DateOnly? day = null)
    {
        var rows = await WithDbAsync(db => db.DropCounters.AsNoTracking().ToListAsync());
        return Sorted(rows.Where(d => day is null || d.Day == day).ToDictionary(d => d.Reason, d => d.Count));
    }

    [Fact]
    public async Task Valid_events_are_stored_with_received_at_and_is_demo_false_by_default()
    {
        var carModel = await CreatePublishedModelAsync();
        var result = await IngestAsync(new IngestAnalyticsInput { Events = { PageView(), CarView(carModel) } });

        result.Accepted.ShouldBe(2);
        result.Rejected.ShouldBe(0);
        var events = await EventsAsync();
        events.Count.ShouldBe(2);
        events.ShouldAllBe(e => e.ReceivedAt == T0 && !e.IsDemo);
        events.Single(e => e.Type == "car_detail_view").CarModelId.ShouldBe(carModel);
        events.Single(e => e.Type == "page_view").ReferrerDomain.ShouldBe("google.com");
        (await DropsAsync()).ShouldBeEmpty();
    }

    [Fact]
    public async Task Events_are_marked_demo_when_the_environment_is_demo()
    {
        var options = GetRequiredService<IOptions<AnalyticsOptions>>().Value;
        options.EventsAreDemo = true;
        try
        {
            await IngestAsync(new IngestAnalyticsInput { Events = { PageView() } });
        }
        finally
        {
            options.EventsAreDemo = false;
        }

        (await EventsAsync()).Single().IsDemo.ShouldBeTrue();
    }

    [Fact]
    public async Task Unknown_car_model_is_dropped_and_counted_while_the_other_events_are_kept()
    {
        var result = await IngestAsync(new IngestAnalyticsInput { Events = { CarView(Guid.NewGuid()), PageView() } });

        result.Accepted.ShouldBe(1);
        result.Rejected.ShouldBe(1);
        (await EventsAsync()).Single().Type.ShouldBe("page_view");
        (await DropsAsync()).ShouldBe(Sorted(new Dictionary<string, long> { ["unknown_car_model"] = 1 }));
    }

    [Fact]
    public async Task Client_clock_off_by_more_than_24_hours_is_dropped_but_exactly_24_hours_is_kept()
    {
        var limit = TimeSpan.FromHours(24);
        var result = await IngestAsync(new IngestAnalyticsInput
        {
            Events =
            {
                PageView(clientAtUtc: T0 - limit - TimeSpan.FromSeconds(1)),
                PageView(clientAtUtc: T0 + limit + TimeSpan.FromSeconds(1)),
                PageView(clientAtUtc: T0 - limit),
                PageView(clientAtUtc: T0 + limit),
            },
        });

        result.Accepted.ShouldBe(2);
        (await EventsAsync()).Count.ShouldBe(2);
        (await DropsAsync()).ShouldBe(Sorted(new Dictionary<string, long> { ["clock_skew"] = 2 }));
    }

    [Fact]
    public async Task Batch_with_only_dropped_counts_upserts_counters_and_stores_no_event()
    {
        var result = await IngestAsync(new IngestAnalyticsInput { Dropped = new() { ["rate_limited"] = 3, ["bot"] = 1 } });

        result.Accepted.ShouldBe(0);
        (await EventsAsync()).ShouldBeEmpty();
        (await DropsAsync(TodayVn)).ShouldBe(Sorted(new Dictionary<string, long> { ["rate_limited"] = 3, ["bot"] = 1 }));
    }

    [Fact]
    public async Task Two_batches_add_up_on_the_same_day_and_reason()
    {
        await IngestAsync(new IngestAnalyticsInput { Dropped = new() { ["rate_limited"] = 3, ["bot"] = 1 } });
        await IngestAsync(new IngestAnalyticsInput { Events = { CarView(Guid.NewGuid()) }, Dropped = new() { ["rate_limited"] = 2, ["admin_session"] = 4 } });

        (await DropsAsync()).ShouldBe(Sorted(new Dictionary<string, long>
        {
            ["rate_limited"] = 5, ["bot"] = 1, ["admin_session"] = 4, ["unknown_car_model"] = 1,
        }));
    }

    [Fact]
    public async Task Drop_counter_day_is_the_Vietnam_calendar_day_not_the_UTC_day()
    {
        // 18:30 UTC ngày 1/12 = 01:30 ngày 2/12 giờ VN.
        TestClock.Set(new DateTime(2026, 12, 1, 18, 30, 0, DateTimeKind.Utc));
        await IngestAsync(new IngestAnalyticsInput { Dropped = new() { ["bot"] = 1 } });

        (await DropsAsync(new DateOnly(2026, 12, 2))).ShouldBe(Sorted(new Dictionary<string, long> { ["bot"] = 1 }));
        (await DropsAsync(new DateOnly(2026, 12, 1))).ShouldBeEmpty();
    }

    [Fact]
    public async Task Unknown_reasons_and_non_positive_counts_in_dropped_are_ignored()
    {
        await IngestAsync(new IngestAnalyticsInput
        {
            Dropped = new() { ["clock_skew"] = 5, ["made_up"] = 9, ["bot"] = 0, ["rate_limited"] = -2, ["admin_session"] = 2 },
        });

        (await DropsAsync()).ShouldBe(Sorted(new Dictionary<string, long> { ["admin_session"] = 2 }));
    }

    [Fact]
    public async Task Malformed_event_is_counted_as_invalid_schema_without_failing_the_batch()
    {
        var bad = new IngestEventInput { Type = "page_view", VisitorId = Guid.NewGuid(), Path = "no-slash", Device = "desktop", ClientAt = new DateTimeOffset(T0) };
        var missingModel = new IngestEventInput { Type = "car_detail_view", VisitorId = Guid.NewGuid(), Path = "/xe", Device = "desktop", ClientAt = new DateTimeOffset(T0) };
        var result = await IngestAsync(new IngestAnalyticsInput { Events = { bad, missingModel, PageView() } });

        result.Accepted.ShouldBe(1);
        (await DropsAsync()).ShouldBe(Sorted(new Dictionary<string, long> { ["invalid_schema"] = 2 }));
    }

    [Fact]
    public async Task Batch_over_ten_events_is_rejected_by_validation()
    {
        var input = new IngestAnalyticsInput { Events = Enumerable.Range(0, 11).Select(_ => PageView()).ToList() };

        await Should.ThrowAsync<Volo.Abp.Validation.AbpValidationException>(() => IngestAsync(input));
        (await EventsAsync()).ShouldBeEmpty();
    }

    [Fact]
    public async Task Events_and_counters_roll_back_together_when_the_transaction_fails()
    {
        // Lỗi sau khi đã ghi: giao dịch quay lui, không còn event hay bộ đếm nào.
        await Should.ThrowAsync<InvalidOperationException>(() => WithUnitOfWorkAsync(new AbpUnitOfWorkOptions { IsTransactional = true }, async () =>
        {
            await Ingest.IngestAsync(new IngestAnalyticsInput { Events = { PageView() }, Dropped = new() { ["bot"] = 1 } });
            throw new InvalidOperationException("boom");
        }));

        (await EventsAsync()).ShouldBeEmpty();
        (await DropsAsync()).ShouldBeEmpty();
    }

    [Fact]
    public async Task Event_table_has_no_ip_or_user_agent_column()
    {
        var columns = await WithDbAsync(async db => await db.Database
            .SqlQuery<string>($"select column_name as \"Value\" from information_schema.columns where table_name = 'ana_events'")
            .ToListAsync());

        columns.ShouldNotContain(c => c.Contains("ip", StringComparison.OrdinalIgnoreCase) && c.Contains("address")
            || c.Contains("agent") || c == "ip" || c == "ua" || c.Contains("user_agent"));
    }
}
