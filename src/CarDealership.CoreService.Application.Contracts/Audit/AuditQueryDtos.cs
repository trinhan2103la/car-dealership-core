using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;

namespace CarDealership.CoreService.Audit;

public class AuditChangeDto
{
    public string Field { get; set; } = string.Empty;
    public object? Before { get; set; }
    public object? After { get; set; }
    /// <summary>true: trường nhạy cảm, chỉ có tên trường, không có giá trị.</summary>
    public bool Sensitive { get; set; }
}

public class AuditEntryDto
{
    public Guid Id { get; set; }
    /// <summary>UTC.</summary>
    public DateTime OccurredAt { get; set; }
    public Guid? ActorId { get; set; }
    /// <summary>Email người thực hiện nếu còn tồn tại.</summary>
    public string? ActorEmail { get; set; }
    public string Action { get; set; } = string.Empty;
    public string EntityType { get; set; } = string.Empty;
    public string EntityId { get; set; } = string.Empty;
    public string CorrelationId { get; set; } = string.Empty;
    public List<AuditChangeDto> Changes { get; set; } = new();
}

public class AuditQueryInput
{
    public Guid? ActorId { get; set; }
    public string? EntityType { get; set; }
    public string? EntityId { get; set; }
    public string? Action { get; set; }
    /// <summary>Biên dưới (gồm), UTC.</summary>
    public DateTime? From { get; set; }
    /// <summary>Biên trên (gồm), UTC.</summary>
    public DateTime? To { get; set; }
    public int Page { get; set; } = 1;
    /// <summary>Mặc định 50, tối đa 100.</summary>
    public int PageSize { get; set; } = 50;
}

/// <summary>Chỉ đọc: không có thao tác sửa hay xóa Audit_Log (Req 17.6).</summary>
public interface IAuditQueryAppService : IApplicationService
{
    Task<PagedResultDto<AuditEntryDto>> GetListAsync(AuditQueryInput input);
}