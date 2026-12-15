using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CarDealership.CoreService.Text;
using Volo.Abp.Domain.Repositories;

namespace CarDealership.CoreService.Showrooms;

/// <summary>
/// Showroom công khai cho BFF/Public_Website. Không có [Authorize] của ABP: không cần phiên Admin, nhưng request vẫn phải qua
/// Edge key + Service_Credential (fallback policy ServiceBff ở Host). Chỉ trả Showroom Active; Inactive giống "không tồn tại".
/// </summary>
public class PublicShowroomAppService : CoreServiceAppService, IPublicShowroomAppService
{
    private readonly IRepository<Showroom, Guid> _showrooms;

    public PublicShowroomAppService(IRepository<Showroom, Guid> showrooms)
    {
        _showrooms = showrooms;
    }

    public virtual async Task<List<PublicShowroomDto>> GetListAsync(PublicShowroomListInput input)
    {
        var active = await _showrooms.GetListAsync(s => s.Status == ShowroomStatus.Active);
        var province = VietnameseText.Normalize(input.Province);
        return active
            .Where(s => province.Length == 0 || VietnameseText.Normalize(s.Province) == province)
            .OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(s => s.Id)
            .Select(ShowroomMapping.ToPublicDto)
            .ToList();
    }
}