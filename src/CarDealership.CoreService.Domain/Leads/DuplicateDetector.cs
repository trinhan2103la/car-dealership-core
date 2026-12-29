using System;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Domain.Services;

namespace CarDealership.CoreService.Leads;

/// <summary>
/// Possible_Duplicate (Req 5.10, 5.13): Lead KHÔNG phải Spam, cùng Normalized_Phone, loại và CarModel (null cũng là một giá trị), tạo trong 24 giờ trước <c>nowUtc</c> (gồm biên).
/// Truy vấn khớp index một phần <c>ix_led_leads_duplicate</c> (<c>WHERE status &lt;&gt; 'Spam'</c>).
/// </summary>
public class DuplicateDetector : DomainService
{
    private readonly IRepository<Lead, Guid> _leads;

    public DuplicateDetector(IRepository<Lead, Guid> leads)
    {
        _leads = leads;
    }

    public virtual async Task<Lead?> FindOriginalAsync(string phoneNormalized, LeadType type, Guid? carModelId, DateTime nowUtc)
    {
        var since = nowUtc - LeadConsts.DuplicateWindow;
        var query = (await _leads.GetQueryableAsync())
            .Where(l => l.PhoneNormalized == phoneNormalized
                        && l.Type == type
                        && l.CarModelId == carModelId
                        && l.Status != LeadStatus.Spam
                        && l.CreationTime >= since)
            .OrderByDescending(l => l.CreationTime);
        return await AsyncExecuter.FirstOrDefaultAsync(query);
    }
}