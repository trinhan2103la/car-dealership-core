using System;
using System.Threading.Tasks;
using CarDealership.CoreService.Contracts.Leads;
using Volo.Abp.DependencyInjection;

namespace CarDealership.CoreService.Leads;

/// <summary>
/// Bản MVP tạm của <see cref="IUpcomingTestDriveCounter"/>: luôn 0 (chưa có Test_Drive_Appointment, Leads xây ở P6).
/// TODO(P6, task Leads): thay bằng bản đếm thật từ module Leads (đăng ký với <c>[Dependency(ReplaceServices = true)]</c>),
/// lịch Registered/Confirmed có thời điểm hẹn sau <c>nowUtc</c> theo Asia/Ho_Chi_Minh (Req 11.7).
/// </summary>
[Dependency(TryRegister = true)]
[ExposeServices(typeof(IUpcomingTestDriveCounter))]
public class NullUpcomingTestDriveCounter : IUpcomingTestDriveCounter, ITransientDependency
{
    public Task<int> CountAsync(Guid showroomId, DateTime nowUtc) => Task.FromResult(0);
}