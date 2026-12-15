using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;

namespace CarDealership.CoreService.Showrooms;

/// <summary>Giờ mở cửa một ngày (giờ địa phương). <c>day</c>: <c>monday</c> … <c>sunday</c>; giờ dạng <c>HH:mm</c>, bỏ trống khi đóng cửa cả ngày.</summary>
public class DayHoursDto
{
    public string? Day { get; set; }

    public bool Closed { get; set; }

    public string? Open { get; set; }

    public string? Close { get; set; }
}

public class ShowroomDto
{
    public Guid Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public string Address { get; set; } = string.Empty;

    public string Province { get; set; } = string.Empty;

    /// <summary>Normalized_Phone <c>+84</c> + 9 chữ số.</summary>
    public string Phone { get; set; } = string.Empty;

    public string? Email { get; set; }

    /// <summary>Đủ 7 ngày, thứ tự Thứ Hai → Chủ nhật.</summary>
    public List<DayHoursDto> OpeningHours { get; set; } = new();

    public decimal? Latitude { get; set; }

    public decimal? Longitude { get; set; }

    public ShowroomStatus Status { get; set; }

    public bool IsDemo { get; set; }

    /// <summary>Gửi lại nguyên giá trị này khi sửa để phát hiện xung đột phiên bản (409).</summary>
    public string ConcurrencyStamp { get; set; } = string.Empty;

    public DateTime CreationTime { get; set; }

    public DateTime? LastModificationTime { get; set; }
}

/// <summary>
/// Dữ liệu tạo/sửa Showroom. Mọi trường kiểm ở domain và trả lỗi THEO TỪNG TRƯỜNG (400), nên không đặt DataAnnotations
/// ở đây (DataAnnotations sẽ dừng ở lỗi đầu tiên và tách lỗi thành hai nguồn).
/// </summary>
public class SaveShowroomInput
{
    public string? Name { get; set; }

    public string? Address { get; set; }

    public string? Province { get; set; }

    /// <summary>Nhận <c>0</c>/<c>84</c>/<c>+84</c> + 9 chữ số, có thể có dấu cách, chấm, gạch nối.</summary>
    public string? Phone { get; set; }

    public string? Email { get; set; }

    public List<DayHoursDto>? OpeningHours { get; set; }

    public decimal? Latitude { get; set; }

    public decimal? Longitude { get; set; }

    /// <summary>Chỉ dùng khi tạo (mặc định Active). Đổi trạng thái sau đó qua endpoint <c>/status</c>.</summary>
    public ShowroomStatus? Status { get; set; }

    /// <summary>Tùy chọn khi sửa: có gửi thì lệch phiên bản trả 409.</summary>
    public string? ConcurrencyStamp { get; set; }
}

public class ShowroomListInput
{
    /// <summary>Tìm theo tên hoặc địa chỉ, không phân biệt hoa thường và dấu tiếng Việt.</summary>
    public string? Keyword { get; set; }

    public ShowroomStatus? Status { get; set; }

    public string? Province { get; set; }

    /// <summary>Bắt đầu từ 1.</summary>
    public int Page { get; set; } = 1;

    /// <summary>Mặc định 20, tối đa 100.</summary>
    public int PageSize { get; set; } = 20;
}

public class ChangeShowroomStatusInput
{
    public ShowroomStatus Status { get; set; }

    public string? ConcurrencyStamp { get; set; }
}

/// <summary>
/// Quản trị Showroom (Req 11). Ghi cần Permission <c>Showrooms.Manage</c>; đọc cần <c>Showrooms.Manage</c> hoặc <c>Leads.View</c>.
/// </summary>
public interface IShowroomAppService : IApplicationService
{
    Task<PagedResultDto<ShowroomDto>> GetListAsync(ShowroomListInput input);

    /// <summary>404 nếu không tồn tại.</summary>
    Task<ShowroomDto> GetAsync(Guid id);

    /// <summary>400 lỗi theo trường (kể cả từng ngày giờ mở cửa); 409 trùng tên (kể cả đồng thời).</summary>
    Task<ShowroomDto> CreateAsync(SaveShowroomInput input);

    /// <summary>400 lỗi theo trường; 409 trùng tên hoặc lệch phiên bản.</summary>
    Task<ShowroomDto> UpdateAsync(Guid id, SaveShowroomInput input);

    /// <summary>422 nếu chuyển Inactive khi còn lịch lái thử tương lai (kèm số lịch cần xử lý).</summary>
    Task<ShowroomDto> ChangeStatusAsync(Guid id, ChangeShowroomStatusInput input);
}

/// <summary>Showroom Active cho Public_Website (không phụ thuộc phiên Admin).</summary>
public class PublicShowroomDto
{
    public Guid Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public string Address { get; set; } = string.Empty;

    public string Province { get; set; } = string.Empty;

    public string Phone { get; set; } = string.Empty;

    public string? Email { get; set; }

    public List<DayHoursDto> OpeningHours { get; set; } = new();

    public decimal? Latitude { get; set; }

    public decimal? Longitude { get; set; }
}

public class PublicShowroomListInput
{
    /// <summary>Lọc theo tỉnh/thành (khớp không phân biệt hoa thường và dấu).</summary>
    public string? Province { get; set; }
}

public interface IPublicShowroomAppService : IApplicationService
{
    /// <summary>Chỉ Showroom Active, sắp theo tên.</summary>
    Task<List<PublicShowroomDto>> GetListAsync(PublicShowroomListInput input);
}

/// <summary>
/// Hợp đồng Showrooms → module khác (Leads ở P6): tra Showroom và Showroom_Scope mà không tham chiếu entity (Req 11, 28.8).
/// </summary>
public interface IShowroomLookup
{
    /// <summary>Null nếu không tồn tại.</summary>
    Task<ShowroomLookupItem?> FindAsync(Guid showroomId);

    /// <summary>Showroom_Scope hiện tại của một Admin_User (rỗng nếu chưa gán).</summary>
    Task<IReadOnlyList<Guid>> GetScopeAsync(Guid userId);

    /// <summary>Mọi Showroom Active, sắp theo tên.</summary>
    Task<IReadOnlyList<ShowroomLookupItem>> GetActiveAsync();
}

public sealed record ShowroomLookupItem(Guid Id, string Name, bool IsActive, IReadOnlyList<DayHoursDto> OpeningHours);

public class UserShowroomsDto
{
    public Guid UserId { get; set; }

    /// <summary>Showroom_Scope hiện tại, sắp tăng dần.</summary>
    public List<Guid> ShowroomIds { get; set; } = new();
}

public class ReplaceUserShowroomsInput
{
    /// <summary>Tập Showroom mới (thay THẾ toàn bộ). Ít nhất một, mọi Showroom phải tồn tại.</summary>
    public List<Guid>? ShowroomIds { get; set; }
}

/// <summary>Showroom_Scope của Admin_User (Req 11.5, 11.6). Cần Permission <c>Users.Manage</c>.</summary>
public interface IAdminUserShowroomAppService : IApplicationService
{
    /// <summary>404 nếu user không tồn tại.</summary>
    Task<UserShowroomsDto> GetAsync(Guid userId);

    /// <summary>
    /// Thay thế toàn bộ Showroom_Scope trong một transaction. 400 tập rỗng hoặc Showroom không tồn tại (theo từng phần tử);
    /// 404 user không tồn tại; 422 user không có Role SalesStaff. Bị từ chối thì scope hiện tại giữ nguyên.
    /// </summary>
    Task<UserShowroomsDto> ReplaceAsync(Guid userId, ReplaceUserShowroomsInput input);
}