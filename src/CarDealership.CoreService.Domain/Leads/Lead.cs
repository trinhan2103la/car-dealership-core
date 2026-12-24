using System;
using System.Collections.Generic;
using System.Linq;
using CarDealership.CoreService.Phones;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;

namespace CarDealership.CoreService.Leads;

/// <summary>Dữ liệu thô của một Lead mới (Req 5). Mọi kiểm tra nằm ở <see cref="Lead.Validate"/> và trả lỗi THEO TỪNG TRƯỜNG.</summary>
public sealed record LeadInput(
    LeadType Type,
    string? FullName,
    string? Phone,
    string? Email,
    string? Message,
    Guid? CarModelId,
    Guid? ShowroomId,
    DateTime? PreferredAtUtc);

/// <summary>
/// Aggregate root Lead (bảng <c>led_leads</c>, Req 5, 12, 13): Consultation_Request, Showroom_Contact và
/// Test_Drive_Appointment dùng chung một bảng; cột lái thử để null với hai loại đầu. <c>car_model_id</c>/<c>showroom_id</c>
/// khác module nên không FK (kiểm qua hợp đồng ở tầng Application). Mọi timestamp lái thử chỉ ghi MỘT lần (Req 13.7);
/// <see cref="Volo.Abp.Domain.Entities.Auditing.AuditedAggregateRoot{TKey}.ConcurrencyStamp"/> bảo đảm hai chuyển trạng thái
/// đồng thời chỉ một thắng (Req 13.9).
/// </summary>
public class Lead : AuditedAggregateRoot<Guid>
{
    public string ReferenceCode { get; private set; } = string.Empty;
    public LeadType Type { get; private set; }
    public LeadStatus Status { get; private set; }
    public string FullName { get; private set; } = string.Empty;
    public string PhoneNormalized { get; private set; } = string.Empty;
    public string? Email { get; private set; }
    public string? Message { get; private set; }
    public Guid? CarModelId { get; private set; }
    public Guid? ShowroomId { get; private set; }
    public DateTime ConsentAt { get; private set; }
    public string ConsentVersion { get; private set; } = string.Empty;
    public Guid? DuplicateOfId { get; private set; }
    public bool IsPossibleDuplicate { get; private set; }
    public DateTime? PreferredAt { get; private set; }
    public DateTime? ConfirmedSlotAt { get; private set; }
    public DateTime? RegisteredAt { get; private set; }
    public DateTime? ConfirmedAt { get; private set; }
    public DateTime? CompletedAt { get; private set; }
    public DateTime? CancelledAt { get; private set; }
    public CancelSource? CancelSource { get; private set; }
    public bool IsDemo { get; private set; }

    private Lead()
    {
        // EF Core
    }

    private Lead(Guid id) : base(id)
    {
    }

    /// <summary>Kiểm dữ liệu; trả lỗi theo từng trường và (khi hợp lệ) số điện thoại đã chuẩn hóa.</summary>
    public static FieldErrors Validate(LeadInput input, out string phoneNormalized)
    {
        var errors = new FieldErrors();
        var name = input.FullName?.Trim() ?? string.Empty;
        if (name.Length is < LeadConsts.FullNameMin or > LeadConsts.FullNameMax)
        {
            errors.Add("fullName", $"Họ tên dài từ {LeadConsts.FullNameMin} đến {LeadConsts.FullNameMax} ký tự.");
        }

        if (!PhoneNumber.TryNormalize(input.Phone, out phoneNormalized))
        {
            errors.Add("phone", "Số điện thoại không hợp lệ.");
        }

        var email = input.Email?.Trim();
        if (!string.IsNullOrEmpty(email)
            && (email.Length > LeadConsts.EmailMax || !new System.ComponentModel.DataAnnotations.EmailAddressAttribute().IsValid(email)))
        {
            errors.Add("email", "Email không hợp lệ.");
        }

        var message = input.Message?.Trim() ?? string.Empty;
        if (input.Type == LeadType.ShowroomContact && message.Length is < LeadConsts.MessageMin or > LeadConsts.MessageMax)
        {
            errors.Add("message", $"Nội dung dài từ {LeadConsts.MessageMin} đến {LeadConsts.MessageMax} ký tự.");
        }
        else if (message.Length > LeadConsts.MessageMax)
        {
            errors.Add("message", $"Nội dung dài tối đa {LeadConsts.MessageMax} ký tự.");
        }

        if (input.Type == LeadType.ShowroomContact && input.ShowroomId is null)
        {
            errors.Add("showroomId", "Chọn showroom.");
        }

        if (input.Type == LeadType.TestDrive)
        {
            if (input.CarModelId is null)
            {
                errors.Add("carModelId", "Chọn mẫu xe.");
            }

            if (input.ShowroomId is null)
            {
                errors.Add("showroomId", "Chọn showroom.");
            }

            if (input.PreferredAtUtc is null)
            {
                errors.Add("preferredAt", "Chọn thời điểm lái thử.");
            }
        }

        return errors;
    }

    /// <summary>
    /// Tạo Lead. <paramref name="spam"/> = true (honeypot) lưu trạng thái Spam, không phải trạng thái khởi đầu (Req 5.12).
    /// Người gọi đã kiểm dữ liệu và các điều kiện liên module (CarModel Published, Showroom Active, cửa sổ lái thử).
    /// </summary>
    public static Lead Create(
        Guid id,
        string referenceCode,
        LeadInput input,
        string phoneNormalized,
        DateTime nowUtc,
        bool spam = false,
        bool isDemo = false)
    {
        if (nowUtc.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException("Thời điểm phải là UTC.", nameof(nowUtc));
        }

        var lead = new Lead(id)
        {
            ReferenceCode = referenceCode,
            Type = input.Type,
            FullName = input.FullName!.Trim(),
            PhoneNormalized = phoneNormalized,
            Email = string.IsNullOrWhiteSpace(input.Email) ? null : input.Email.Trim(),
            Message = string.IsNullOrWhiteSpace(input.Message) ? null : input.Message.Trim(),
            CarModelId = input.CarModelId,
            ShowroomId = input.ShowroomId,
            ConsentAt = nowUtc,
            ConsentVersion = LeadConsts.CurrentConsentVersion,
            IsDemo = isDemo,
        };

        if (input.Type == LeadType.TestDrive)
        {
            lead.PreferredAt = input.PreferredAtUtc;
            lead.RegisteredAt = nowUtc;
        }

        lead.Status = spam
            ? LeadStatus.Spam
            : input.Type == LeadType.TestDrive ? LeadStatus.Registered : LeadStatus.New;
        return lead;
    }

    /// <summary>Gắn cờ Possible_Duplicate (Req 5.10). Chỉ gọi lúc tạo.</summary>
    public void MarkPossibleDuplicate(Guid duplicateOfId)
    {
        IsPossibleDuplicate = true;
        DuplicateOfId = duplicateOfId;
    }

    /// <summary>Đặt nguồn demo (seed).</summary>
    public void MarkDemo() => IsDemo = true;

    /// <summary>
    /// Đổi trạng thái Consultation/ShowroomContact (Req 12). Ngoài bảng → 422 giữ nguyên trạng thái. Closed/Spam cần lý do
    /// 5–500 ký tự sau trim, thiếu → lỗi validation theo trường <c>reason</c>. Trả lý do đã trim (để ghi lịch sử).
    /// </summary>
    public string? ChangeStatus(LeadStatus to, string? reason)
    {
        if (Type == LeadType.TestDrive || !LeadStateMachine.IsAllowed(Status, to))
        {
            throw InvalidTransition(Status, to, Type == LeadType.TestDrive ? Array.Empty<LeadStatus>() : LeadStateMachine.AllowedTargets(Status));
        }

        string? trimmed = reason?.Trim();
        if (LeadStateMachine.RequiresReason(to))
        {
            if (trimmed is null || trimmed.Length is < LeadConsts.ReasonMin or > LeadConsts.ReasonMax)
            {
                new FieldErrors().Add("reason", $"Lý do dài từ {LeadConsts.ReasonMin} đến {LeadConsts.ReasonMax} ký tự.").ThrowIfAny();
            }
        }
        else
        {
            trimmed = null;
        }

        Status = to;
        return trimmed;
    }

    /// <summary>Xác nhận lịch lái thử (Req 13.3, 13.4): giờ phải ở tương lai và trong giờ mở cửa; ghi <c>confirmed_at</c> một lần.</summary>
    public void Confirm(DateTime? slotUtc, DateTime nowUtc, IReadOnlyList<OpeningWindow> openingHours)
    {
        EnsureTestDrive(LeadStatus.Confirmed);
        if (slotUtc is null)
        {
            throw RuleViolation("confirmedSlotAt", "Cần thời điểm lái thử đã xác nhận.");
        }

        if (slotUtc <= nowUtc)
        {
            throw RuleViolation("confirmedSlotAt", "Thời điểm xác nhận phải sau thời điểm hiện tại.");
        }

        if (!TestDriveWindow.IsWithinOpeningHours(slotUtc.Value, openingHours))
        {
            throw RuleViolation("confirmedSlotAt", "Thời điểm xác nhận phải nằm trong giờ mở cửa của showroom.");
        }

        Status = LeadStatus.Confirmed;
        ConfirmedSlotAt = slotUtc;
        ConfirmedAt ??= nowUtc;
    }

    /// <summary>Hoàn thành: không trước thời điểm đã xác nhận (Req 13.5).</summary>
    public void Complete(DateTime nowUtc)
    {
        EnsureTestDrive(LeadStatus.Completed);
        if (ConfirmedSlotAt is { } slot && nowUtc < slot)
        {
            throw RuleViolation("status", "Chưa đến thời điểm lái thử đã xác nhận nên chưa thể hoàn thành.");
        }

        Status = LeadStatus.Completed;
        CompletedAt ??= nowUtc;
    }

    /// <summary>Hủy: cần lý do 1–500 ký tự và nguồn Customer|Showroom (Req 13.6). Trả lý do đã trim.</summary>
    public string Cancel(string? reason, CancelSource? source, DateTime nowUtc)
    {
        EnsureTestDrive(LeadStatus.Cancelled);
        var trimmed = reason?.Trim() ?? string.Empty;
        if (trimmed.Length is < LeadConsts.CancelReasonMin or > LeadConsts.CancelReasonMax)
        {
            throw RuleViolation("reason", $"Lý do hủy dài từ {LeadConsts.CancelReasonMin} đến {LeadConsts.CancelReasonMax} ký tự.");
        }

        if (source is null || !Enum.IsDefined(source.Value))
        {
            throw RuleViolation("cancelSource", "Nguồn hủy phải là Customer hoặc Showroom.");
        }

        Status = LeadStatus.Cancelled;
        CancelSource = source;
        CancelledAt ??= nowUtc;
        return trimmed;
    }

    /// <summary>Kiểm chuyển trạng thái lái thử có nằm trong bảng 4 chuyển; ngoài bảng → 422 (Req 13.2). Không đổi gì.</summary>
    public void EnsureTestDriveTransitionAllowed(LeadStatus target) => EnsureTestDrive(target);

    private void EnsureTestDrive(LeadStatus target)
    {
        if (Type != LeadType.TestDrive || !TestDriveStateMachine.IsAllowed(Status, target))
        {
            throw InvalidTransition(Status, target, Type == LeadType.TestDrive ? TestDriveStateMachine.AllowedTargets(Status) : Array.Empty<LeadStatus>());
        }
    }

    private static BusinessException InvalidTransition(LeadStatus from, LeadStatus to, IReadOnlyList<LeadStatus> allowed) =>
        new BusinessException(LeadErrorCodes.InvalidTransition, $"Không thể chuyển từ {from} sang {to}.")
            .WithData("currentState", from.ToString())
            .WithData("allowedTargets", allowed.Select(a => a.ToString()).ToArray());

    private static BusinessException RuleViolation(string field, string message) =>
        new BusinessException(LeadErrorCodes.TestDriveRule, message).WithData("field", field);
}