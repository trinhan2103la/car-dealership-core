namespace CarDealership.CoreService.Identity;

/// <summary>
/// Mã lỗi nghiệp vụ của quản trị Admin_User (BusinessException.Code). Ánh xạ HTTP ở <c>CoreServiceHttpApiModule</c>:
/// trùng email → 409, còn lại → 422.
/// </summary>
public static class AdminUserErrorCodes
{
    /// <summary>422. Thao tác sẽ làm không còn SuperAdmin nào đang Active (Req 15.6).</summary>
    public const string LastSuperAdmin = "Identity:LastSuperAdmin";

    /// <summary>409. Data["field"] = "email".</summary>
    public const string DuplicateEmail = "Identity:DuplicateEmail";
}