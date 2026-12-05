using System;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Testcontainers.PostgreSql;
using Xunit;

namespace CarDealership.CoreService.EntityFrameworkCore;

/// <summary>
/// Một container PostgreSQL 18 cho CẢ collection test EF Core (không phải mỗi class một container).
/// xUnit tạo fixture này trước test đầu tiên của collection và hủy sau test cuối.
/// - InitializeAsync: khởi động container, áp migration thật (không dùng EnsureCreated).
/// - ResetDatabase: TRUNCATE mọi bảng trừ lịch sử migration; module test gọi trước mỗi test.
/// Cần Docker đang chạy (Docker Desktop ở máy dev; runner ubuntu-latest của GitHub có sẵn).
/// </summary>
public class PostgresFixture : IAsyncLifetime
{
    public const string Image = "postgres:18";

    private static string? _connectionString;

    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder(Image).Build();

    /// <summary>Chuỗi kết nối tới container; chỉ có sau khi fixture khởi động.</summary>
    public static string ConnectionString => _connectionString
        ?? throw new InvalidOperationException(
            "PostgresFixture chua khoi dong. Class test EF Core phai co " +
            "[Collection(CoreServiceTestConsts.CollectionDefinitionName)].");

    public async Task InitializeAsync()
    {
        await _container.StartAsync();
        _connectionString = _container.GetConnectionString();

        // Giống CoreServiceEntityFrameworkCoreModule; đặt sớm vì migration chạy trước khi ABP khởi động.
        AppContext.SetSwitch("Npgsql.EnableLegacyTimestampBehavior", true);

        // Giống môi trường thật: migration chạy bằng role chủ (superuser của container), còn ứng dụng dùng
        // role riêng. Role phải có TRƯỚC khi migrate vì migration AddAuditEntries REVOKE trên role này.
        await CreateAppRoleAsync();
        Environment.SetEnvironmentVariable("DB_APP_ROLE", AppRole);

        var options = new DbContextOptionsBuilder<CoreServiceHttpApiHostMigrationsDbContext>()
            .UseNpgsql(_connectionString)
            .Options;

        // Migrations nằm ở host/ (CoreServiceHttpApiHostMigrationsDbContext), cùng model với CoreServiceDbContext.
        await using var dbContext = new CoreServiceHttpApiHostMigrationsDbContext(options);
        await dbContext.Database.MigrateAsync();
    }

    /// <summary>Role DB mà "ứng dụng" dùng trong test (khác role migrator).</summary>
    public const string AppRole = "cdp_app_test";

    /// <summary>Mật khẩu chỉ dùng cho container test tạm, không phải bí mật.</summary>
    private const string AppRolePassword = "app_role_test_pw";

    /// <summary>Chuỗi kết nối tới cùng database nhưng bằng role ứng dụng (không phải owner).</summary>
    public static string AppConnectionString => new NpgsqlConnectionStringBuilder(ConnectionString)
    {
        Username = AppRole,
        Password = AppRolePassword,
        Pooling = false,
    }.ConnectionString;

    private async Task CreateAppRoleAsync()
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync();

        // Mô phỏng init-app-role.sh của deploy: role có DML mặc định trên bảng do role migrator tạo sau này.
        await using var command = connection.CreateCommand();
        command.CommandText = $"""
            CREATE ROLE {AppRole} LOGIN PASSWORD '{AppRolePassword}';
            GRANT USAGE ON SCHEMA public TO {AppRole};
            ALTER DEFAULT PRIVILEGES IN SCHEMA public GRANT SELECT, INSERT, UPDATE, DELETE, TRUNCATE ON TABLES TO {AppRole};
            """;
        await command.ExecuteNonQueryAsync();
    }

    public async Task DisposeAsync()
    {
        _connectionString = null;
        await _container.DisposeAsync();
    }

    public static void ResetDatabase()
    {
        using var connection = new NpgsqlConnection(ConnectionString);
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = """
            DO $$
            DECLARE tables text;
            BEGIN
                SELECT string_agg(format('%I.%I', schemaname, tablename), ', ')
                  INTO tables
                  FROM pg_tables
                 WHERE schemaname = 'public'
                   AND tablename <> '__EFMigrationsHistory';

                IF tables IS NOT NULL THEN
                    EXECUTE 'TRUNCATE TABLE ' || tables || ' RESTART IDENTITY CASCADE';
                END IF;
            END $$;
            """;
        command.ExecuteNonQuery();
    }
}
