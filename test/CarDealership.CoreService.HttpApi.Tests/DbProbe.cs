using System;
using System.Net.Sockets;
using Npgsql;

namespace CarDealership.CoreService;

/// <summary>
/// Quyết định các test cần PostgreSQL thật có chạy hay không: cổng đóng thì trả false (test tự bỏ qua);
/// cổng mở nhưng DB CHƯA migrate thì NÉM LỖI (AbpRequestLocalizationMiddleware đọc AbpSettings trước mọi request); mở và đã migrate thì trả true.
/// </summary>
public static class DbProbe
{
    static DbProbe()
    {
        // Npgsql đọc công tắc legacy timestamp MỘT LẦN khi khởi tạo kiểu tĩnh; probe mở kết nối TRƯỚC khi host đặt công tắc, nên không đặt ở đây thì INSERT DateTime Kind=Utc vào "timestamp without time zone" lỗi 500.
        AppContext.SetSwitch("Npgsql.EnableLegacyTimestampBehavior", true);
    }

    private const string DefaultConnectionString =
        "Host=localhost;Port=5432;Database=cdp;User ID=cdp;Password=cdp_dev_pw;Timeout=5;";

    public static bool IsMigratedDatabaseAvailable()
    {
        // Lấy ĐÚNG host/port của DB từ ConnectionStrings__Default, không dò cứng 127.0.0.1:5432 (va chạm với Testcontainers của project khác, flaky).
        var connectionString =
            Environment.GetEnvironmentVariable("ConnectionStrings__Default") ?? DefaultConnectionString;

        var builder = new NpgsqlConnectionStringBuilder(connectionString);
        var host = string.IsNullOrWhiteSpace(builder.Host) ? "localhost" : builder.Host;
        var port = builder.Port;

        // "localhost" thử ::1 trước và ăn hết timeout trước khi rơi về 127.0.0.1; ép IPv4 để tránh trễ ::1 như ghi chú gốc.
        var probeHost = string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase) ? "127.0.0.1" : host;

        if (!IsPortOpen(probeHost, port))
        {
            // Trên CI, "không có DB" là LỖI chứ không được bỏ qua: nếu không, mọi test cần DB sẽ lặng lẽ xanh giả.
            if (string.Equals(Environment.GetEnvironmentVariable("REQUIRE_DB_TESTS"), "true", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(
                    $"REQUIRE_DB_TESTS=true nhung khong ket noi duoc PostgreSQL o {probeHost}:{port} " +
                    $"(host/port lay tu ConnectionStrings__Default). Test can DB khong duoc phep bi bo qua tren CI.");
            }

            return false;
        }

        using var connection = new NpgsqlConnection(connectionString);
        connection.Open();
        using var command = new NpgsqlCommand("select to_regclass('public.\"AbpSettings\"') is not null", connection);
        var migrated = (bool)command.ExecuteScalar()!;

        if (!migrated)
        {
            throw new InvalidOperationException(
                "PostgreSQL dang chay nhung chua migrate (thieu bang AbpSettings). " +
                "Chay migration (host --migrate) truoc khi test: " +
                "docker compose -f deploy/docker-compose.yml --env-file deploy/.env run --rm migrator " +
                "(hoac dotnet run --project host/CarDealership.CoreService.HttpApi.Host -- --migrate).");
        }

        return true;
    }

    // Dò TCP bằng host/port đã resolve (IPv4 tường minh khi là localhost): "localhost" thử ::1 trước và ăn hết timeout nên test cần DB bị bỏ qua lặng lẽ (xanh giả).
    // Thử lại vài nhịp vì probe chạy giữa lúc nhiều test song song khởi động, một lần WaitOne ngắn có thể báo "cổng đóng" giả.
    private static bool IsPortOpen(string host, int port, int timeoutMs = 500, int attempts = 5)
    {
        for (var attempt = 0; attempt < attempts; attempt++)
        {
            try
            {
                using var client = new TcpClient();
                var connect = client.BeginConnect(host, port, null, null);
                var ok = connect.AsyncWaitHandle.WaitOne(TimeSpan.FromMilliseconds(timeoutMs));
                if (ok)
                {
                    client.EndConnect(connect);
                    if (client.Connected)
                    {
                        return true;
                    }
                }
            }
            catch
            {
                // Nuốt lỗi và thử lại: cổng có thể chưa mở ở nhịp này.
            }

            if (attempt < attempts - 1)
            {
                System.Threading.Thread.Sleep(200);
            }
        }

        return false;
    }
}
