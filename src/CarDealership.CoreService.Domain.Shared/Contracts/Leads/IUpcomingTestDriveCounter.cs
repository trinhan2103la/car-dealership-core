using System;
using System.Threading.Tasks;

namespace CarDealership.CoreService.Contracts.Leads;

/// <summary>
/// Hợp đồng Showrooms → Leads (Req 11.7, 28.8): đếm Test_Drive_Appointment Registered/Confirmed của một Showroom có hẹn SAU <paramref name="nowUtc"/>.
/// Đặt ở Domain.Shared vì <c>ShowroomStatusManager</c> ở Domain cần dùng mà Domain không tham chiếu Application.Contracts.
/// </summary>
public interface IUpcomingTestDriveCounter
{
    Task<int> CountAsync(Guid showroomId, DateTime nowUtc);
}