using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using CarDealership.CoreService.Identity.Permissions;
using Microsoft.AspNetCore.Authorization;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;
using AbpIdentityUser = Volo.Abp.Identity.IdentityUser;

namespace CarDealership.CoreService.Audit;

/// <summary>
/// Truy vấn Audit_Log (Req 17.6–17.8). Cần <c>AuditLog.View</c>. Chỉ đọc: service này không có thao tác ghi, sửa hay xóa.
/// Sắp theo <c>occurred_at</c> giảm dần; các bộ lọc kết hợp AND.
/// </summary>
[Authorize(AppPermissions.AuditLogView)]
public class AuditQueryAppService : CoreServiceAppService, IAuditQueryAppService
{
    public const int DefaultPageSize = 50;
    public const int MaxPageSize = 100;

    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    private readonly IRepository<AuditEntry, Guid> _entries;
    private readonly IRepository<AbpIdentityUser, Guid> _users;

    public AuditQueryAppService(IRepository<AuditEntry, Guid> entries, IRepository<AbpIdentityUser, Guid> users)
    {
        _entries = entries;
        _users = users;
    }

    public virtual async Task<PagedResultDto<AuditEntryDto>> GetListAsync(AuditQueryInput input)
    {
        var errors = new FieldErrors();
        if (input.Page < 1)
        {
            errors.Add("page", "Số trang bắt đầu từ 1.");
        }

        if (input.PageSize is < 1 or > MaxPageSize)
        {
            errors.Add("pageSize", $"Kích thước trang phải từ 1 đến {MaxPageSize}.");
        }

        if (input.From is not null && input.To is not null && input.From > input.To)
        {
            errors.Add("from", "Thời điểm bắt đầu phải trước hoặc bằng thời điểm kết thúc.");
        }

        errors.ThrowIfAny();

        var from = input.From is null ? (DateTime?)null : AsUtc(input.From.Value);
        var to = input.To is null ? (DateTime?)null : AsUtc(input.To.Value);
        var entityType = input.EntityType?.Trim();
        var entityId = input.EntityId?.Trim();
        var action = input.Action?.Trim();

        var query = (await _entries.GetQueryableAsync())
            .Where(e => input.ActorId == null || e.ActorId == input.ActorId)
            .Where(e => string.IsNullOrEmpty(entityType) || e.EntityType == entityType)
            .Where(e => string.IsNullOrEmpty(entityId) || e.EntityId == entityId)
            .Where(e => string.IsNullOrEmpty(action) || e.Action == action)
            .Where(e => from == null || e.OccurredAt >= from)
            .Where(e => to == null || e.OccurredAt <= to);

        var total = await AsyncExecuter.CountAsync(query);
        var page = await AsyncExecuter.ToListAsync(
            query.OrderByDescending(e => e.OccurredAt).ThenByDescending(e => e.Id)
                .Skip((input.Page - 1) * input.PageSize).Take(input.PageSize));

        var actorIds = page.Where(e => e.ActorId != null).Select(e => e.ActorId!.Value).Distinct().ToList();
        var emails = actorIds.Count == 0
            ? new Dictionary<Guid, string?>()
            : (await _users.GetListAsync(u => actorIds.Contains(u.Id))).ToDictionary(u => u.Id, u => u.Email);

        return new PagedResultDto<AuditEntryDto>(total, page.Select(e => ToDto(e, emails)).ToList());
    }

    private static DateTime AsUtc(DateTime value) =>
        value.Kind == DateTimeKind.Utc ? value : DateTime.SpecifyKind(value.ToUniversalTime(), DateTimeKind.Utc);

    private static AuditEntryDto ToDto(AuditEntry e, IReadOnlyDictionary<Guid, string?> emails) => new()
    {
        Id = e.Id,
        OccurredAt = e.OccurredAt,
        ActorId = e.ActorId,
        ActorEmail = e.ActorId is { } id ? emails.GetValueOrDefault(id) : null,
        Action = e.Action,
        EntityType = e.EntityType,
        EntityId = e.EntityId,
        CorrelationId = e.CorrelationId,
        Changes = ParseChanges(e.Changes),
    };

    private static List<AuditChangeDto> ParseChanges(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Array)
            {
                return new List<AuditChangeDto>();
            }

            return doc.RootElement.EnumerateArray().Select(item =>
            {
                var hasBefore = item.TryGetProperty("before", out var b);
                var hasAfter = item.TryGetProperty("after", out var a);
                return new AuditChangeDto
                {
                    Field = item.TryGetProperty("field", out var f) ? f.GetString() ?? string.Empty : string.Empty,
                    Before = hasBefore ? b.Clone() : null,
                    After = hasAfter ? a.Clone() : null,
                    // Trường nhạy cảm chỉ được ghi tên (AuditDiff bỏ before/after).
                    Sensitive = !hasBefore && !hasAfter,
                };
            }).ToList();
        }
        catch (JsonException)
        {
            return new List<AuditChangeDto>();
        }
    }
}