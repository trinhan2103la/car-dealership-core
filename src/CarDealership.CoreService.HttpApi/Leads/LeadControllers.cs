using System;
using System.Threading.Tasks;
using CarDealership.CoreService.Controllers;
using Microsoft.AspNetCore.Mvc;
using Volo.Abp.Application.Dtos;

namespace CarDealership.CoreService.Leads;

/// <summary>
/// Nhận Lead công khai (chỉ BFF gọi; Edge key + Service_Credential scope=bff). 400 lỗi theo trường (CarModel không Published,
/// Showroom không Active, thời điểm lái thử ngoài cửa sổ hoặc giờ mở cửa).
/// </summary>
[Route("api/leads/public")]
public class PublicLeadController : CoreServiceController
{
    private readonly ILeadSubmissionAppService _submission;

    public PublicLeadController(ILeadSubmissionAppService submission)
    {
        _submission = submission;
    }

    [HttpPost]
    public virtual Task<SubmitLeadResultDto> SubmitAsync([FromBody] SubmitLeadInput input) => _submission.SubmitAsync(input);
}

/// <summary>
/// Lead quản trị (chỉ BFF gọi). Quyền kiểm ở service: đọc <c>Leads.View</c>, ghi <c>Leads.Manage</c>; 404 cho Lead không tồn tại
/// hoặc ngoài Showroom_Scope; 422 chuyển trạng thái không hợp lệ; 409 lệch phiên bản.
/// </summary>
[Route("api/leads")]
public class LeadController : CoreServiceController
{
    private readonly ILeadQueryAppService _query;
    private readonly ILeadAdminAppService _admin;

    public LeadController(ILeadQueryAppService query, ILeadAdminAppService admin)
    {
        _query = query;
        _admin = admin;
    }

    [HttpGet]
    public virtual Task<PagedResultDto<LeadListItemDto>> GetListAsync([FromQuery] LeadListInput input) => _query.GetListAsync(input);

    [HttpGet("{id:guid}")]
    public virtual Task<LeadDetailDto> GetAsync(Guid id) => _query.GetAsync(id);

    [HttpPost("{id:guid}/transitions")]
    public virtual Task<LeadDetailDto> ChangeStatusAsync(Guid id, [FromBody] ChangeLeadStatusInput input) => _admin.ChangeStatusAsync(id, input);

    [HttpPost("{id:guid}/notes")]
    public virtual Task<LeadDetailDto> AddNoteAsync(Guid id, [FromBody] AddLeadNoteInput input) => _admin.AddNoteAsync(id, input);
}

/// <summary>Lịch lái thử quản trị (chỉ BFF gọi).</summary>
[Route("api/leads/test-drives")]
public class TestDriveController : CoreServiceController
{
    private readonly ILeadQueryAppService _query;
    private readonly ITestDriveAdminAppService _admin;

    public TestDriveController(ILeadQueryAppService query, ITestDriveAdminAppService admin)
    {
        _query = query;
        _admin = admin;
    }

    [HttpGet]
    public virtual Task<PagedResultDto<LeadListItemDto>> GetListAsync([FromQuery] TestDriveListInput input) => _query.GetTestDriveListAsync(input);

    [HttpGet("{id:guid}")]
    public virtual Task<LeadDetailDto> GetAsync(Guid id) => _query.GetAsync(id);

    [HttpPost("{id:guid}/transitions")]
    public virtual Task<LeadDetailDto> TransitionAsync(Guid id, [FromBody] TestDriveTransitionInput input) => _admin.TransitionAsync(id, input);
}