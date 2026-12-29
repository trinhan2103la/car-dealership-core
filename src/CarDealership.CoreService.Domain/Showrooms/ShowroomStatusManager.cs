using System;
using System.Threading.Tasks;
using CarDealership.CoreService.Contracts.Leads;
using Volo.Abp.Domain.Services;

namespace CarDealership.CoreService.Showrooms;

/// <summary>
/// Domain service đổi trạng thái Showroom (Req 11.7): chuyển Inactive khi còn lịch lái thử tương lai thì giữ Active và ném 422 kèm số lịch cần xử lý.
/// Chỉ phụ thuộc hợp đồng <see cref="IUpcomingTestDriveCounter"/>, không tham chiếu entity của Leads (Req 28.8).
/// </summary>
public class ShowroomStatusManager : DomainService
{
    private readonly IUpcomingTestDriveCounter _upcomingTestDrives;

    public ShowroomStatusManager(IUpcomingTestDriveCounter upcomingTestDrives)
    {
        _upcomingTestDrives = upcomingTestDrives;
    }

    /// <param name="nowUtc">Thời điểm hiện tại (UTC); lịch "sau hiện tại" do bên Leads quy đổi sang Asia/Ho_Chi_Minh.</param>
    public async Task ChangeStatusAsync(Showroom showroom, ShowroomStatus target, DateTime nowUtc)
    {
        if (target == ShowroomStatus.Inactive && showroom.Status != ShowroomStatus.Inactive)
        {
            var upcoming = await _upcomingTestDrives.CountAsync(showroom.Id, nowUtc);
            if (upcoming > 0)
            {
                throw ShowroomExceptions.HasUpcomingTestDrives(upcoming);
            }
        }

        showroom.SetStatus(target);
    }
}