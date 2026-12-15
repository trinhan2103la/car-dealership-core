using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Shouldly;
using Xunit;

namespace CarDealership.CoreService.Showrooms;

/// <summary>Task 4.4, 4.8, 4.9: bảng/ràng buộc/index sau migration thật (thay cho kiểm tay bằng psql \d).</summary>
[Collection(CoreServiceTestConsts.CollectionDefinitionName)]
[Trait("Category", "Integration")]
public class ShowroomSchemaTests : AdminTestBase
{
    private Task<string[]> IndexesAsync(string table) =>
        WithDbAsync(async db => (await db.Database
                .SqlQuery<string>($"select indexdef as \"Value\" from pg_indexes where tablename = {table}")
                .ToListAsync())
            .ToArray());

    private Task<string[]> ChecksAsync(string table) =>
        WithDbAsync(async db => (await db.Database
                .SqlQuery<string>($"select conname as \"Value\" from pg_constraint where contype = 'c' and conrelid = {table}::regclass")
                .ToListAsync())
            .ToArray());

    private Task<string> ColumnTypeAsync(string table, string column) =>
        WithDbAsync(db => db.Database
            .SqlQuery<string>($"select data_type as \"Value\" from information_schema.columns where table_name = {table} and column_name = {column}")
            .SingleAsync());

    [Fact]
    public async Task Showrooms_have_unique_lower_name_and_jsonb_opening_hours()
    {
        (await IndexesAsync("shr_showrooms"))
            .ShouldContain(i => i.Contains("ux_shr_showrooms_lower_name") && i.Contains("UNIQUE") && i.Contains("lower(name)"));
        (await ColumnTypeAsync("shr_showrooms", "opening_hours")).ShouldBe("jsonb");
        (await ColumnTypeAsync("shr_showrooms", "latitude")).ShouldBe("numeric");
    }

    [Fact]
    public async Task Showrooms_have_checks_for_phone_status_hours_and_coordinates()
    {
        var checks = await ChecksAsync("shr_showrooms");

        checks.ShouldContain("ck_shr_showrooms_phone");
        checks.ShouldContain("ck_shr_showrooms_status");
        checks.ShouldContain("ck_shr_showrooms_opening_hours");
        checks.ShouldContain("ck_shr_showrooms_coordinates");
    }

    [Fact]
    public async Task Showrooms_have_concurrency_stamp_and_audited_columns_in_snake_case()
    {
        foreach (var column in new[] { "concurrency_stamp", "creation_time", "last_modification_time", "is_demo" })
        {
            (await ColumnTypeAsync("shr_showrooms", column)).ShouldNotBeNullOrEmpty();
        }
    }

    [Fact]
    public async Task User_showrooms_have_composite_pk_fk_to_showrooms_and_no_fk_to_abp_users()
    {
        var foreignKeys = await WithDbAsync(db => db.Database
            .SqlQuery<string>($"select confrelid::regclass::text as \"Value\" from pg_constraint where contype = 'f' and conrelid = 'shr_user_showrooms'::regclass")
            .ToListAsync());
        var pkColumns = await WithDbAsync(db => db.Database
            .SqlQuery<string>($"select a.attname as \"Value\" from pg_index i join pg_attribute a on a.attrelid = i.indrelid and a.attnum = any(i.indkey) where i.indrelid = 'shr_user_showrooms'::regclass and i.indisprimary order by a.attnum")
            .ToListAsync());

        foreignKeys.ShouldBe(new[] { "shr_showrooms" });
        pkColumns.OrderBy(c => c).ShouldBe(new[] { "showroom_id", "user_id" });
    }

    [Fact]
    public async Task Site_settings_table_allows_a_single_row_with_jsonb_values()
    {
        (await ColumnTypeAsync("set_site_settings", "values")).ShouldBe("jsonb");
        (await ChecksAsync("set_site_settings")).ShouldContain("ck_set_site_settings_singleton");

        var ex = await Should.ThrowAsync<Exception>(() => WithDbAsync(db => db.Database.ExecuteSqlRawAsync(
            "insert into set_site_settings (id, \"values\", extra_properties, concurrency_stamp, creation_time) " +
            "values ('00000000-0000-0000-0000-0000000000b2', '{{}}', '{{}}', 'x', now())")));
        ex.ToString().ShouldContain("ck_set_site_settings_singleton");
    }
}