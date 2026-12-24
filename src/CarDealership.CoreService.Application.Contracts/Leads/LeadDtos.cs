using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;

namespace CarDealership.CoreService.Leads;

// ---------------------------------------------------------------- Gửi Lead công khai (BFF → Core, Req 5)

/// <summary>
/// Dữ liệu một Lead công khai. BFF đã validate lại toàn bộ; Core vẫn kiểm điều kiện nghiệp vụ liên module và trả lỗi THEO
/// TỪNG TRƯỜNG (400) nên không đặt DataAnnotations ở đây.
/// </summary>
public class SubmitLeadInput
{
    public LeadType Type { get; set; }
    public string? FullName { get; set; }

    /// <summary>Nhận <c>0</c>/<c>84</c>/<c>+84</c> + 9 chữ số, có thể có dấu cách, chấm, gạch nối.</summary>
    public string? Phone { get; set; }

    public string? Email { get; set; }
    public string? Message { get; set; }
    public Guid? CarModelId { get; set; }
    public Guid? ShowroomId { get; set; }

    /// <summary>Test_Drive: thời điểm mong muốn, ISO 8601 có offset (được quy về UTC).</summary>
    public DateTimeOffset? PreferredAt { get; set; }

    /// <summary>Visitor đã tích đồng ý xử lý dữ liệu cá nhân (BFF kiểm; Core kiểm lại).</summary>
    public bool Consent { get; set; }

    /// <summary>Trường honeypot có giá trị: lưu Lead trạng thái <c>Spam</c> nhưng phản hồi giống thật (Req 5.12).</summary>
    public bool Honeypot { get; set; }
}

public class SubmitLeadResultDto
{
    /// <summary>Mã tham chiếu duy nhất trả cho khách (Req 5.9).</summary>
    public string ReferenceCode { get; set; } = string.Empty;
}

public interface ILeadSubmissionAppService : IApplicationService
{
    Task<SubmitLeadResultDto> SubmitAsync(SubmitLeadInput input);
}

// ---------------------------------------------------------------- Truy vấn quản trị (Req 12.10–12.13, 13.11)

public class LeadHistoryDto
{
    public Guid Id { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid? ActorId { get; set; }
    public string? ActorEmail { get; set; }
    public LeadStatus? FromStatus { get; set; }
    public LeadStatus? ToStatus { get; set; }
    public string? Note { get; set; }
}

/// <summary>Một dòng danh sách: SĐT và email đã che (Req 12.12).</summary>
public class LeadListItemDto
{
    public Guid Id { get; set; }
    public string ReferenceCode { get; set; } = string.Empty;
    public LeadType Type { get; set; }
    public LeadStatus Status { get; set; }
    public string FullName { get; set; } = string.Empty;

    /// <summary>Ví dụ <c>09xx xxx 123</c>.</summary>
    public string PhoneMasked { get; set; } = string.Empty;

    /// <summary>Ví dụ <c>n***@example.com</c>.</summary>
    public string? EmailMasked { get; set; }

    public Guid? CarModelId { get; set; }
    public Guid? ShowroomId { get; set; }
    public bool IsPossibleDuplicate { get; set; }
    public DateTime? PreferredAt { get; set; }
    public DateTime? ConfirmedSlotAt { get; set; }
    public DateTime CreationTime { get; set; }
}

public class RelatedLeadDto
{
    public Guid Id { get; set; }
    public string ReferenceCode { get; set; } = string.Empty;
    public LeadType Type { get; set; }
    public LeadStatus Status { get; set; }
    public DateTime CreationTime { get; set; }
}

/// <summary>Chi tiết đầy đủ, chỉ cho Admin_User có <c>Leads.View</c> và Lead trong phạm vi được xem (Req 12.13).</summary>
public class LeadDetailDto
{
    public Guid Id { get; set; }
    public string ReferenceCode { get; set; } = string.Empty;
    public LeadType Type { get; set; }
    public LeadStatus Status { get; set; }
    public string FullName { get; set; } = string.Empty;
    public string Phone { get; set; } = string.Empty;
    public string? Email { get; set; }
    public string? Message { get; set; }
    public Guid? CarModelId { get; set; }
    public Guid? ShowroomId { get; set; }
    public DateTime ConsentAt { get; set; }
    public string ConsentVersion { get; set; } = string.Empty;
    public bool IsPossibleDuplicate { get; set; }
    public Guid? DuplicateOfId { get; set; }
    public DateTime? PreferredAt { get; set; }
    public DateTime? ConfirmedSlotAt { get; set; }
    public DateTime? RegisteredAt { get; set; }
    public DateTime? ConfirmedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
    public DateTime? CancelledAt { get; set; }
    public CancelSource? CancelSource { get; set; }
    public bool IsDemo { get; set; }
    public string ConcurrencyStamp { get; set; } = string.Empty;
    public DateTime CreationTime { get; set; }

    /// <summary>Các đích hợp lệ từ trạng thái hiện tại (rỗng nếu đã kết thúc).</summary>
    public List<LeadStatus> AllowedTargets { get; set; } = new();

    public List<LeadHistoryDto> History { get; set; } = new();

    /// <summary>Lead liên quan (cùng chuỗi duplicate) mà người xem được phép xem (Req 12.11).</summary>
    public List<RelatedLeadDto> Related { get; set; } = new();
}

public class LeadListInput
{
    public LeadType? Type { get; set; }
    public LeadStatus? Status { get; set; }
    public Guid? ShowroomId { get; set; }
    public Guid? CarModelId { get; set; }

    /// <summary>Biên dưới (gồm) của thời gian tạo, UTC.</summary>
    public DateTime? From { get; set; }

    /// <summary>Biên trên (gồm) của thời gian tạo, UTC.</summary>
    public DateTime? To { get; set; }

    public bool? IsPossibleDuplicate { get; set; }
    public int Page { get; set; } = 1;

    /// <summary>Mặc định và tối đa 50.</summary>
    public int PageSize { get; set; } = LeadConsts.AdminPageSizeDefault;
}

public class TestDriveListInput
{
    public LeadStatus? Status { get; set; }
    public Guid? ShowroomId { get; set; }
    public Guid? CarModelId { get; set; }

    /// <summary>Biên dưới (gồm) của thời điểm lái thử (đã xác nhận, nếu chưa thì mong muốn), UTC.</summary>
    public DateTime? From { get; set; }

    public DateTime? To { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = LeadConsts.AdminPageSizeDefault;
}

public interface ILeadQueryAppService : IApplicationService
{
    Task<PagedResultDto<LeadListItemDto>> GetListAsync(LeadListInput input);
    Task<LeadDetailDto> GetAsync(Guid id);
    Task<PagedResultDto<LeadListItemDto>> GetTestDriveListAsync(TestDriveListInput input);
}

// ---------------------------------------------------------------- Thao tác quản trị (Req 12.3–12.7, 13.2–13.9)

public class ChangeLeadStatusInput
{
    public LeadStatus To { get; set; }

    /// <summary>Bắt buộc 5–500 ký tự khi sang Closed hoặc Spam.</summary>
    public string? Reason { get; set; }

    public string? ConcurrencyStamp { get; set; }
}

public class AddLeadNoteInput
{
    /// <summary>1–2000 ký tự sau trim.</summary>
    public string? Note { get; set; }
}

public class TestDriveTransitionInput
{
    public LeadStatus To { get; set; }

    /// <summary>Confirmed: thời điểm lái thử đã xác nhận (ISO 8601 có offset).</summary>
    public DateTimeOffset? ConfirmedSlotAt { get; set; }

    /// <summary>Cancelled: lý do 1–500 ký tự.</summary>
    public string? Reason { get; set; }

    public CancelSource? CancelSource { get; set; }
    public string? ConcurrencyStamp { get; set; }
}

public interface ILeadAdminAppService : IApplicationService
{
    Task<LeadDetailDto> ChangeStatusAsync(Guid id, ChangeLeadStatusInput input);
    Task<LeadDetailDto> AddNoteAsync(Guid id, AddLeadNoteInput input);
}

public interface ITestDriveAdminAppService : IApplicationService
{
    Task<LeadDetailDto> TransitionAsync(Guid id, TestDriveTransitionInput input);
}
