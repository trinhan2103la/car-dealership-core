using System.Collections.Generic;
using System.Threading.Tasks;
using Volo.Abp.Application.Services;

namespace CarDealership.CoreService.Identity;

public class RoleMatrixCellDto
{
    public string Permission { get; set; } = string.Empty;
    public bool Granted { get; set; }
    /// <summary>Phạm vi dữ liệu khi có quyền, ví dụ "Showroom_Scope"; null nếu toàn hệ thống.</summary>
    public string? Scope { get; set; }
}

public class RoleMatrixRowDto
{
    public string Role { get; set; } = string.Empty;
    public List<RoleMatrixCellDto> Cells { get; set; } = new();
}

/// <summary>Ma trận Role × Permission (4 × 9), chỉ đọc.</summary>
public class RoleMatrixDto
{
    public List<string> Permissions { get; set; } = new();
    public List<RoleMatrixRowDto> Rows { get; set; } = new();
}

public interface IRoleMatrixAppService : IApplicationService
{
    Task<RoleMatrixDto> GetAsync();
}