using System.Text.Json.Serialization;
namespace CarDealership.CoreService.Leads;

/// <summary>Loại Lead (Req 5): tư vấn, đăng ký lái thử (Test_Drive_Appointment), liên hệ showroom.</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum LeadType
{
    Consultation,
    TestDrive,
    ShowroomContact,
}

/// <summary>
/// Trạng thái dùng chung một cột: New/Contacted cho Consultation và ShowroomContact; Registered/Confirmed/Completed/Cancelled
/// cho TestDrive; Closed và Spam là trạng thái kết thúc của hai loại đầu. Lưu dạng chuỗi.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum LeadStatus
{
    New,
    Contacted,
    Closed,
    Spam,
    Registered,
    Confirmed,
    Completed,
    Cancelled,
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum CancelSource
{
    Customer,
    Showroom,
}

/// <summary>Giới hạn của module Leads (Req 5, 12, 13). Một nguồn duy nhất cho validation, mapping và test.</summary>
public static class LeadConsts
{
    public const int FullNameMin = 2;
    public const int FullNameMax = 100;
    public const int EmailMax = 254;
    public const int MessageMin = 10;
    public const int MessageMax = 1000;
    public const int ReasonMin = 5;
    public const int ReasonMax = 500;
    public const int NoteMin = 1;
    public const int NoteMax = 2000;
    public const int CancelReasonMin = 1;
    public const int CancelReasonMax = 500;
    public const int ReferenceCodeMaxLength = 32;
    public const int ConsentVersionMaxLength = 50;
    public const int AdminPageSizeDefault = 50;
    public const int AdminPageSizeMax = 50;

    /// <summary>Phiên bản văn bản đồng ý xử lý dữ liệu cá nhân hiện hành (ghi cùng thời điểm đồng ý).</summary>
    public const string CurrentConsentVersion = "2026-11-v1";

    /// <summary>Loại thực thể ghi trong <c>aud_entries.entity_type</c> (Req 17.1).</summary>
    public const string EntityType = "Lead";

    /// <summary>Test_Drive_Appointment phải đặt trước ít nhất 24 giờ (Req 5.5).</summary>
    public static readonly System.TimeSpan TestDriveMinLead = System.TimeSpan.FromHours(24);

    /// <summary>... và tối đa 60 ngày (Req 5.5).</summary>
    public static readonly System.TimeSpan TestDriveMaxLead = System.TimeSpan.FromDays(60);

    /// <summary>Possible_Duplicate: cùng điện thoại, loại, CarModel trong 24 giờ trước (Req 5.10).</summary>
    public static readonly System.TimeSpan DuplicateWindow = System.TimeSpan.FromHours(24);
}

public static class LeadErrorCodes
{
    /// <summary>422. Data: currentState, allowedTargets.</summary>
    public const string InvalidTransition = "Lead:InvalidTransition";

    /// <summary>422. Vi phạm guard của Test_Drive (giờ mở cửa, quá khứ, lý do hủy...). Data["field"] là trường lỗi.</summary>
    public const string TestDriveRule = "TestDrive:RuleViolation";
}