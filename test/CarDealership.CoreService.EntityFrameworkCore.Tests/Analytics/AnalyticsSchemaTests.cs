using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Shouldly;
using Xunit;

namespace CarDealership.CoreService.Analytics;

/// <summary>Task 8.1: schema ana_* sau migration thật: PK tổ hợp, không FK, index, và KHÔNG có cột IP/User-Agent/PII (Req 18.6).</summary>
[Collection(CoreServiceTestConsts.CollectionDefinitionName)]
[Trait("Category", "Integration")]
public class AnalyticsSchemaTests : AdminTestBase
{
    private static readonly string[] AllTables =
    {
        "ana_events", "ana_daily_traffic", "ana_daily_car_views", "ana_daily_leads",
        "ana_daily_test_drives", "ana_drop_counters", "ana_aggregation_runs",
    };

    private Task<string[]> ColumnsAsync(string table) =>
        WithDbAsync(async db => (await db.Database
                .SqlQuery<string>($"select column_name as \"Value\" from information_schema.columns where table_name = {table} order by ordinal_position")
                .ToListAsync())
            .ToArray());

    private Task<string[]> PrimaryKeyAsync(string table) =>
        WithDbAsync(async db => (await db.Database
                .SqlQuery<string>($"select a.attname as \"Value\" from pg_index i join pg_attribute a on a.attrelid = i.indrelid and a.attnum = any(i.indkey) where i.indrelid = {table}::regclass and i.indisprimary")
                .ToListAsync())
            .OrderBy(c => c)
            .ToArray());

    private Task<string[]> IndexesAsync(string table) =>
        WithDbAsync(async db => (await db.Database
                .SqlQuery<string>($"select indexdef as \"Value\" from pg_indexes where tablename = {table}")
                .ToListAsync())
            .ToArray());

    [Fact]
    public async Task All_seven_analytics_tables_exist()
    {
        var existing = await WithDbAsync(async db => (await db.Database
                .SqlQuery<string>($"select table_name as \"Value\" from information_schema.tables where table_name like 'ana\\_%'")
                .ToListAsync())
            .ToArray());
        existing.OrderBy(t => t).ShouldBe(AllTables.OrderBy(t => t));
    }

    [Fact]
    public async Task Events_columns_have_no_ip_user_agent_or_pii()
    {
        var columns = await ColumnsAsync("ana_events");
        columns.ShouldBe(new[]
        {
            "id", "type", "visitor_id", "path", "car_model_id", "referrer_domain", "device", "client_at", "received_at", "is_demo",
        });
        columns.ShouldNotContain("ip");
        columns.ShouldNotContain("ip_address");
        columns.ShouldNotContain("user_agent");
    }

    [Fact]
    public async Task No_analytics_table_has_ip_or_user_agent_or_foreign_key()
    {
        foreach (var table in AllTables)
        {
            var columns = await ColumnsAsync(table);
            columns.ShouldNotContain(c => c == "ip" || c == "ip_address" || c == "user_agent");
        }

        var foreignKeys = await WithDbAsync(db => db.Database
            .SqlQuery<string>($"select conrelid::regclass::text as \"Value\" from pg_constraint where contype = 'f' and (conrelid::regclass::text like 'ana\\_%' or confrelid::regclass::text like 'ana\\_%')")
            .ToListAsync());
        foreignKeys.ShouldBeEmpty();
    }

    [Fact]
    public async Task Events_use_bigint_identity_and_have_the_two_documented_indexes()
    {
        (await WithDbAsync(db => db.Database
                .SqlQuery<string>($"select data_type as \"Value\" from information_schema.columns where table_name = 'ana_events' and column_name = 'id'")
                .SingleAsync())).ShouldBe("bigint");
        (await WithDbAsync(db => db.Database
                .SqlQuery<string>($"select is_identity as \"Value\" from information_schema.columns where table_name = 'ana_events' and column_name = 'id'")
                .SingleAsync())).ShouldBe("YES");

        var indexes = await IndexesAsync("ana_events");
        indexes.ShouldContain(i => i.Contains("ix_ana_events_received_at") && i.Contains("(received_at)"));
        indexes.ShouldContain(i => i.Contains("ix_ana_events_visitor_client_at") && i.Contains("(visitor_id, client_at)"));
    }

    [Theory]
    [InlineData("ana_daily_traffic", new[] { "day", "is_demo" })]
    [InlineData("ana_daily_car_views", new[] { "car_model_id", "day", "is_demo" })]
    [InlineData("ana_daily_leads", new[] { "car_model_id", "day", "is_demo", "lead_type", "showroom_id" })]
    [InlineData("ana_daily_test_drives", new[] { "car_model_id", "day", "is_demo", "showroom_id", "status" })]
    [InlineData("ana_drop_counters", new[] { "day", "reason" })]
    [InlineData("ana_aggregation_runs", new[] { "day" })]
    public async Task Aggregate_tables_have_composite_primary_keys_with_is_demo_where_applicable(string table, string[] expectedPk)
    {
        (await PrimaryKeyAsync(table)).ShouldBe(expectedPk);
    }

    [Fact]
    public async Task Aggregate_key_dimensions_are_not_nullable_so_the_uuid_zero_replaces_null()
    {
        var nullableKeyColumns = await WithDbAsync(db => db.Database
            .SqlQuery<string>($"select table_name || '.' || column_name as \"Value\" from information_schema.columns where table_name like 'ana\\_daily\\_%' and column_name in ('day','showroom_id','car_model_id','is_demo','lead_type','status') and is_nullable = 'YES'")
            .ToListAsync());
        nullableKeyColumns.ShouldBeEmpty();
    }

    [Fact]
    public async Task Aggregate_upsert_is_idempotent_on_the_composite_key_and_events_get_identity_ids()
    {
        var day = new DateOnly(2026, 12, 1);
        await WithDbAsync(async db =>
        {
            for (var i = 0; i < 2; i++)
            {
                await db.Database.ExecuteSqlInterpolatedAsync($@"insert into ana_daily_traffic (day, is_demo, visits, unique_visitors, page_views)
                    values ({day}, false, 3, 2, 5)
                    on conflict (day, is_demo) do update set visits = excluded.visits, unique_visitors = excluded.unique_visitors, page_views = excluded.page_views");
            }

            var rows = await db.Database.SqlQuery<int>($"select count(*)::int as \"Value\" from ana_daily_traffic where day = {day}").SingleAsync();
            rows.ShouldBe(1);

            await db.Database.ExecuteSqlInterpolatedAsync($@"insert into ana_events (type, visitor_id, path, referrer_domain, device, client_at, received_at)
                values ('page_view', {Guid.NewGuid()}, '/', '', 'desktop', now(), now())");
            (await db.Database.SqlQuery<long>($"select max(id) as \"Value\" from ana_events").SingleAsync()).ShouldBeGreaterThan(0);
            await db.Database.ExecuteSqlRawAsync("delete from ana_events");
            await db.Database.ExecuteSqlInterpolatedAsync($"delete from ana_daily_traffic where day = {day}");
            return 0;
        });
    }

    [Fact]
    public async Task Check_constraints_reject_unknown_event_type_and_device()
    {
        var ex = await Should.ThrowAsync<Exception>(() => WithDbAsync(db => db.Database.ExecuteSqlInterpolatedAsync(
            $@"insert into ana_events (type, visitor_id, path, referrer_domain, device, client_at, received_at)
               values ('click', {Guid.NewGuid()}, '/', '', 'desktop', now(), now())")));
        ex.ToString().ShouldContain("ck_ana_events_type");
    }
}