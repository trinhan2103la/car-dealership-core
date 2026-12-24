using System;
using System.Threading.Tasks;
using Shouldly;
using Xunit;
namespace CarDealership.CoreService.Leads;
/// <summary>Task 7.19 (Req 11.7): đếm lịch lái thử còn hiệu lực của Showroom (thay bộ đếm rỗng của P3).</summary>
[Collection(CoreServiceTestConsts.CollectionDefinitionName)]
[Trait("Category", "Integration")]
public class UpcomingTestDriveCounterTests : LeadTestBase
{
    [Fact]
    public async Task Counts_future_Registered_and_Confirmed_of_that_showroom_only()
    {
        var model = await CreatePublishedModelAsync();
        var showroom = await CreateShowroomAsync();
        var otherShowroom = await CreateShowroomAsync();
        var registered = await LeadIdAsync((await SubmitAsync(TestDrive(model, showroom, T0.AddHours(30), "0911111111"))).ReferenceCode);
        var confirmed = await LeadIdAsync((await SubmitAsync(TestDrive(model, showroom, T0.AddHours(30), "0922222222"))).ReferenceCode);
        var cancelled = await LeadIdAsync((await SubmitAsync(TestDrive(model, showroom, T0.AddHours(30), "0933333333"))).ReferenceCode);
        await SubmitAsync(TestDrive(model, otherShowroom, T0.AddHours(30), "0944444444"));
        await AsAdminAsync(() => TestDriveAdmin.TransitionAsync(confirmed, new TestDriveTransitionInput { To = LeadStatus.Confirmed, ConfirmedSlotAt = new DateTimeOffset(T0.AddHours(50)) }));
        await AsAdminAsync(() => TestDriveAdmin.TransitionAsync(cancelled, new TestDriveTransitionInput { To = LeadStatus.Cancelled, Reason = "Bận", CancelSource = CancelSource.Customer }));
        var counter = GetRequiredService<UpcomingTestDriveCounter>();
        (await WithUnitOfWorkAsync(() => counter.CountAsync(showroom, T0))).ShouldBe(2);
        // Sau giờ mong muốn của lịch Registered (T0+30h) nhưng trước giờ đã xác nhận (T0+50h).
        (await WithUnitOfWorkAsync(() => counter.CountAsync(showroom, T0.AddHours(30)))).ShouldBe(1);
        (await WithUnitOfWorkAsync(() => counter.CountAsync(showroom, T0.AddHours(50)))).ShouldBe(0);
        registered.ShouldNotBe(Guid.Empty);
    }
}
