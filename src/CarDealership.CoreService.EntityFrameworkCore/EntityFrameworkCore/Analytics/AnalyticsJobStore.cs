using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Linq;
using System.Threading.Tasks;
using CarDealership.CoreService.Analytics;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Volo.Abp.DependencyInjection;
using Volo.Abp.EntityFrameworkCore;

namespace CarDealership.CoreService.EntityFrameworkCore.Analytics;

/// <summary>
/// Phiên job analytics. Gọi <see cref="TryBeginAsync"/> bên trong một unit of work KHÔNG transaction đang mở (chủ phiên mở nó):
/// store lấy DbContext của unit of work đó, mở và GIỮ kết nối, rồi <c>pg_try_advisory_lock(hashtextextended(name, 0))</c>.
/// Khóa advisory ở mức session nên gắn với kết nối; nếu kết nối đi qua pooler chế độ transaction, khóa sẽ mất, vì vậy
/// Core_API phải nối PostgreSQL trực tiếp hoặc qua pooler chế độ session. Mỗi ngày aggregate là một transaction riêng
/// trên cùng kết nối.
/// </summary>
public class AnalyticsJobStore : IAnalyticsJobStore, ITransientDependency
{
    private readonly IDbContextProvider<CoreServiceDbContext> _dbContextProvider;

    public AnalyticsJobStore(IDbContextProvider<CoreServiceDbContext> dbContextProvider)
    {
        _dbContextProvider = dbContextProvider;
    }

    public virtual async Task<IAnalyticsJobSession?> TryBeginAsync(string lockName)
    {
        var db = await _dbContextProvider.GetDbContextAsync();
        await db.Database.OpenConnectionAsync();
        try
        {
            if (!await TryLockAsync(db, lockName))
            {
                await db.Database.CloseConnectionAsync();
                return null;
            }
        }
        catch
        {
            await db.Database.CloseConnectionAsync();
            throw;
        }

        return new AnalyticsJobSession(db, lockName);
    }

    private static async Task<bool> TryLockAsync(CoreServiceDbContext db, string lockName)
    {
        await using var command = Command(db, "SELECT pg_try_advisory_lock(hashtextextended(@name, 0))", ("name", lockName));
        return (bool)(await command.ExecuteScalarAsync() ?? false);
    }

    internal static DbCommand Command(CoreServiceDbContext db, string sql, params (string Name, object Value)[] parameters)
    {
        var command = db.Database.GetDbConnection().CreateCommand();
        command.CommandText = sql;
        var current = db.Database.CurrentTransaction;
        if (current is not null)
        {
            command.Transaction = current.GetDbTransaction();
        }

        foreach (var (name, value) in parameters)
        {
            var p = command.CreateParameter();
            p.ParameterName = name;
            p.Value = value;
            command.Parameters.Add(p);
        }

        return command;
    }

    private sealed class AnalyticsJobSession : IAnalyticsJobSession
    {
        private readonly CoreServiceDbContext _db;
        private readonly string _lockName;

        public AnalyticsJobSession(CoreServiceDbContext db, string lockName)
        {
            _db = db;
            _lockName = lockName;
        }

        public async Task<IReadOnlyDictionary<DateOnly, string>> GetRunStatusesAsync(DateOnly from, DateOnly to)
        {
            var rows = await _db.AggregationRuns.AsNoTracking()
                .Where(r => r.Day >= from && r.Day <= to)
                .Select(r => new { r.Day, r.Status })
                .ToListAsync();
            return rows.ToDictionary(r => r.Day, r => r.Status);
        }

        public async Task<AggregationDayInputs> LoadDayInputsAsync(DateOnly day)
        {
            var eventsFrom = AnalyticsTime.StartOfDayUtc(day.AddDays(-CarViewAggregator.LookbackDays));
            var dayStart = AnalyticsTime.StartOfDayUtc(day);
            var dayEnd = AnalyticsTime.StartOfDayUtc(day.AddDays(1));

            var events = await _db.AnalyticsEvents.AsNoTracking()
                .Where(e => e.ClientAt >= eventsFrom && e.ClientAt < dayEnd)
                .OrderBy(e => e.Id)
                .ToListAsync();

            var leads = await _db.Leads.AsNoTracking()
                .Where(l => l.CreationTime >= dayStart && l.CreationTime < dayEnd)
                .Select(l => new { l.Type, l.Status, l.IsDemo, l.ShowroomId, l.CarModelId, l.CreationTime })
                .ToListAsync();

            return new AggregationDayInputs(
                events,
                leads.Select(l => new LeadFact(
                    l.Type.ToString(), l.Status.ToString(), l.IsDemo, l.ShowroomId, l.CarModelId,
                    DateTime.SpecifyKind(l.CreationTime, DateTimeKind.Utc))).ToList());
        }

        public async Task ReplaceDayAsync(DateOnly day, AggregationDayResult result, DateTime computedAtUtc)
        {
            await using var transaction = await _db.Database.BeginTransactionAsync();
            try
            {
                await _db.DailyTraffic.Where(x => x.Day == day).ExecuteDeleteAsync();
                await _db.DailyCarViews.Where(x => x.Day == day).ExecuteDeleteAsync();
                await _db.DailyLeads.Where(x => x.Day == day).ExecuteDeleteAsync();
                await _db.DailyTestDrives.Where(x => x.Day == day).ExecuteDeleteAsync();

                _db.DailyTraffic.AddRange(result.Traffic);
                _db.DailyCarViews.AddRange(result.CarViews);
                _db.DailyLeads.AddRange(result.Leads);
                _db.DailyTestDrives.AddRange(result.TestDrives);
                await _db.SaveChangesAsync();

                await UpsertRunAsync(day, AggregationRun.Succeeded, computedAtUtc, null);
                await transaction.CommitAsync();
            }
            catch
            {
                await transaction.RollbackAsync();
                throw;
            }
            finally
            {
                _db.ChangeTracker.Clear();
            }
        }

        public Task RecordFailureAsync(DateOnly day, string error, DateTime computedAtUtc) =>
            UpsertRunAsync(day, AggregationRun.Failed, computedAtUtc, error);

        public async Task<int> DeleteExpiredEventsAsync(DateTime cutoffUtc, int batchSize)
        {
            await using var command = Command(
                _db,
                """
                DELETE FROM ana_events WHERE id IN (
                    SELECT e.id FROM ana_events e
                    WHERE e.received_at < @cutoff
                      AND EXISTS (SELECT 1 FROM ana_aggregation_runs r
                                   WHERE r.status = 'Succeeded' AND r.day = (e.received_at AT TIME ZONE 'Asia/Ho_Chi_Minh')::date)
                      AND EXISTS (SELECT 1 FROM ana_aggregation_runs r
                                   WHERE r.status = 'Succeeded' AND r.day = (e.client_at AT TIME ZONE 'Asia/Ho_Chi_Minh')::date)
                    ORDER BY e.id
                    LIMIT @batch)
                """,
                ("cutoff", DateTime.SpecifyKind(cutoffUtc, DateTimeKind.Utc)),
                ("batch", batchSize));
            return await command.ExecuteNonQueryAsync();
        }

        private async Task UpsertRunAsync(DateOnly day, string status, DateTime computedAtUtc, string? error)
        {
            await using var command = Command(
                _db,
                """
                INSERT INTO ana_aggregation_runs (day, status, computed_at, error) VALUES (@day, @status, @at, @error)
                ON CONFLICT (day) DO UPDATE SET status = EXCLUDED.status, computed_at = EXCLUDED.computed_at, error = EXCLUDED.error
                """,
                ("day", day), ("status", status), ("at", DateTime.SpecifyKind(computedAtUtc, DateTimeKind.Utc)),
                ("error", (object?)error ?? DBNull.Value));
            await command.ExecuteNonQueryAsync();
        }

        public async ValueTask DisposeAsync()
        {
            try
            {
                await using var command = Command(_db, "SELECT pg_advisory_unlock(hashtextextended(@name, 0))", ("name", _lockName));
                await command.ExecuteScalarAsync();
            }
            catch
            {
                // Kết nối hỏng thì PostgreSQL tự nhả khóa khi phiên kết thúc.
            }
            finally
            {
                await _db.Database.CloseConnectionAsync();
            }
        }
    }
}
