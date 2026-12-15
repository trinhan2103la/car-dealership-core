using System;
using System.Threading.Tasks;
using CarDealership.CoreService.Controllers;
using Microsoft.AspNetCore.Mvc;
using Volo.Abp.Application.Dtos;

namespace CarDealership.CoreService.Showrooms;

/// <summary>
/// Quản trị Showroom (chỉ BFF gọi, Service_Credential scope=bff). Quyền kiểm ở <see cref="ShowroomAppService"/>:
/// ghi cần <c>Showrooms.Manage</c>, đọc cần <c>Showrooms.Manage</c> hoặc <c>Leads.View</c>.
/// 400 lỗi theo trường (kể cả từng ngày giờ mở cửa), 403 thiếu quyền, 404 không tồn tại, 409 trùng tên hoặc lệch phiên bản,
/// 422 chuyển Inactive khi còn lịch lái thử tương lai.
/// </summary>
[Route("api/showrooms")]
public class ShowroomController : CoreServiceController
{
    private readonly IShowroomAppService _showrooms;

    public ShowroomController(IShowroomAppService showrooms)
    {
        _showrooms = showrooms;
    }

    [HttpGet]
    public virtual Task<PagedResultDto<ShowroomDto>> GetListAsync([FromQuery] ShowroomListInput input) => _showrooms.GetListAsync(input);

    [HttpGet("{id:guid}")]
    public virtual Task<ShowroomDto> GetAsync(Guid id) => _showrooms.GetAsync(id);

    [HttpPost]
    public virtual Task<ShowroomDto> CreateAsync([FromBody] SaveShowroomInput input) => _showrooms.CreateAsync(input);

    [HttpPut("{id:guid}")]
    public virtual Task<ShowroomDto> UpdateAsync(Guid id, [FromBody] SaveShowroomInput input) => _showrooms.UpdateAsync(id, input);

    [HttpPost("{id:guid}/status")]
    public virtual Task<ShowroomDto> ChangeStatusAsync(Guid id, [FromBody] ChangeShowroomStatusInput input) =>
        _showrooms.ChangeStatusAsync(id, input);
}