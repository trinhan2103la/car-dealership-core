using Volo.Abp;

namespace CarDealership.CoreService.Showrooms;

/// <summary>
/// Tạo <see cref="BusinessException"/> của Showrooms với mã ổn định và dữ liệu kèm theo (trả trong <c>error.data</c>).
/// Tên khóa trong Data trùng quy ước của Catalog (ADR-017): <c>field</c> cho 409.
/// </summary>
public static class ShowroomExceptions
{
    public static BusinessException Duplicate(string field) =>
        new BusinessException(ShowroomErrorCodes.Duplicate, $"Giá trị của '{field}' đã tồn tại.")
            .WithData("field", field);

    public static BusinessException HasUpcomingTestDrives(int count) =>
        new BusinessException(
                ShowroomErrorCodes.HasUpcomingTestDrives,
                $"Showroom còn {count} lịch lái thử sắp tới cần xử lý trước khi chuyển sang Inactive.")
            .WithData("upcomingTestDriveCount", count);

    public static BusinessException ScopeUserNotSalesStaff() =>
        new BusinessException(
            ShowroomErrorCodes.ScopeUserNotSalesStaff,
            "Chỉ nhân viên có Role SalesStaff mới được gán Showroom.");
}