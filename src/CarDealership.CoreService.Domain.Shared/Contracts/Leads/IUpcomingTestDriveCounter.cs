using System;
using System.Threading.Tasks;

namespace CarDealership.CoreService.Contracts.Leads;

/// <summary>
/// Hợp đồng Showrooms → Leads (Req 11.7, 28.8): đếm Test_Drive_Appointment trạng thái Registered hoặc Confirmed của một
/// Showroom có thời điểm hẹn SAU <paramref name="nowUtc"/>. Không FK, không tham chiếu entity Lead.
/// Đặt ở Domain.Shared (namespace <c>...Contracts.Leads</c>, không nằm trong namespace nội bộ của module Leads) vì
/// <c>ShowroomStatusManager</c> ở Domain cần dùng mà Domain không tham chiếu Application.Contracts.
/// Bản MVP tạm là <c>NullUpcomingTestDriveCounter</c> (luôn 0); P6 thay bằng bản đếm thật từ Leads.
/// </summary>
public interface IUpcomingTestDriveCounter
{
    Task<int> CountAsync(Guid showroomId, DateTime nowUtc);
}