using System.Threading.Tasks;
using CarDealership.CoreService.Controllers;
using Microsoft.AspNetCore.Mvc;
using Volo.Abp.Application.Dtos;

namespace CarDealership.CoreService.Audit;

/// <summary>Truy vấn Audit_Log (chỉ BFF gọi, chỉ đọc). Quyền <c>AuditLog.View</c> kiểm ở service. Không có route sửa/xóa.</summary>
[Route("api/app/audit-entries")]
public class AuditEntryController : CoreServiceController
{
    private readonly IAuditQueryAppService _audit;

    public AuditEntryController(IAuditQueryAppService audit)
    {
        _audit = audit;
    }

    [HttpGet]
    public virtual Task<PagedResultDto<AuditEntryDto>> GetListAsync([FromQuery] AuditQueryInput input) => _audit.GetListAsync(input);
}