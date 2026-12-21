using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;

namespace CarDealership.CoreService.Identity;

public class AdminUserDto
{
    public Guid Id { get; set; }
    public string Email { get; set; } = string.Empty;
    public bool IsActive { get; set; }
    /// <summary>Tên Role (SuperAdmin, ContentEditor, SalesStaff, Viewer), sắp theo thứ tự cố định của <see cref="AppRoles.All"/>.</summary>
    public List<string> Roles { get; set; } = new();
    public string ConcurrencyStamp { get; set; } = string.Empty;
    public DateTime CreationTime { get; set; }
    public DateTime? LastModificationTime { get; set; }
}

public class AdminUserListInput
{
    /// <summary>Tìm theo email, không phân biệt hoa thường.</summary>
    public string? Keyword { get; set; }
    public bool? IsActive { get; set; }
    public string? Role { get; set; }
    /// <summary>Bắt đầu từ 1.</summary>
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 20;
}

/// <summary>Lỗi kiểm ở service và trả THEO TỪNG TRƯỜNG (400), nên không đặt DataAnnotations ở đây.</summary>
public class CreateAdminUserInput
{
    public string? Email { get; set; }
    /// <summary>12–128 ký tự và đủ độ phức tạp theo chính sách. Không bao giờ được ghi log hay audit.</summary>
    public string? Password { get; set; }
    public List<string>? Roles { get; set; }
}

public class UpdateAdminUserInput
{
    public string? Email { get; set; }
    public string? ConcurrencyStamp { get; set; }
}

public class ReplaceAdminUserRolesInput
{
    public List<string>? Roles { get; set; }
    public string? ConcurrencyStamp { get; set; }
}

public interface IAdminUserAppService : IApplicationService
{
    Task<PagedResultDto<AdminUserDto>> GetListAsync(AdminUserListInput input);
    Task<AdminUserDto> GetAsync(Guid id);
    Task<AdminUserDto> CreateAsync(CreateAdminUserInput input);
    Task<AdminUserDto> UpdateAsync(Guid id, UpdateAdminUserInput input);
    /// <summary>Thay THẾ toàn bộ Role. Gỡ SalesStaff thì xóa luôn Showroom_Scope.</summary>
    Task<AdminUserDto> ReplaceRolesAsync(Guid id, ReplaceAdminUserRolesInput input);
    Task<AdminUserDto> DeactivateAsync(Guid id);
    Task<AdminUserDto> ActivateAsync(Guid id);
}