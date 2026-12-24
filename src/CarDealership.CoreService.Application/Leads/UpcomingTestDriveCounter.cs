using System;
using System.Linq;
using System.Threading.Tasks;
using CarDealership.CoreService.Contracts.Leads;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Linq;

namespace CarDealership.CoreService.Leads;

/// <summary>
/// Đếm lịch lái thử còn hiệu lực của một Showroom (Req 11.7): Registered có thời điểm mong muốn, hoặc Confirmed có thời điểm
/// đã xác nhận, SAU <c>nowUtc</c>. Thay <c>NullUpcomingTestDriveCounter</c> của P3.
/// </summary>
public class UpcomingTestDriveCounter : IUpcomingTestDriveCounter, ITransientDependency
{
    private readonly IRepository<Lead, Guid> _leads;
    private readonly IAsyncQueryableExecuter _executer;

    public UpcomingTestDriveCounter(IRepository<Lead, Guid> leads, IAsyncQueryableExecuter executer)
    {
        _leads = leads;
        _executer = executer;
    }

    public async Task<int> CountAsync(Guid showroomId, DateTime nowUtc)
    {
        var query = (await _leads.GetQueryableAsync()).Where(l =>
            l.Type == LeadType.TestDrive
            && l.ShowroomId == showroomId
            && ((l.Status == LeadStatus.Registered && l.PreferredAt > nowUtc)
                || (l.Status == LeadStatus.Confirmed && l.ConfirmedSlotAt > nowUtc)));
        return await _executer.CountAsync(query);
    }
}