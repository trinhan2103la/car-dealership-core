namespace CarDealership.CoreService.Showrooms;

/// <summary>
/// Mã lỗi nghiệp vụ của Showrooms (BusinessException.Code). Ánh xạ HTTP ở <c>CoreServiceHttpApiModule</c>:
/// trùng → 409, còn lại → 422. Lỗi validation theo trường là 400 (AbpValidationException), không tồn tại là 404,
/// lệch ConcurrencyStamp là 409 (AbpDbConcurrencyException).
/// </summary>
public static class ShowroomErrorCodes
{
    /// <summary>409. Data["field"] = "name".</summary>
    public const string Duplicate = "Showroom:Duplicate";

    /// <summary>422. Data["upcomingTestDriveCount"] = số lịch lái thử tương lai cần xử lý trước (Req 11.7).</summary>
    public const string HasUpcomingTestDrives = "Showroom:HasUpcomingTestDrives";

    /// <summary>422. Chỉ Admin_User có Role SalesStaff mới có Showroom_Scope (Req 11.6).</summary>
    public const string ScopeUserNotSalesStaff = "Showroom:ScopeUserNotSalesStaff";
}