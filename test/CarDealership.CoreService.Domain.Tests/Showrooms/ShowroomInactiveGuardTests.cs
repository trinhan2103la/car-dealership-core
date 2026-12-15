using System;
using System.Threading.Tasks;
using CarDealership.CoreService.Contracts.Leads;
using Shouldly;
using Volo.Abp;
using Xunit;

namespace CarDealership.CoreService.Showrooms;

/// <summary>Task 4.7 (Req 11.7): chặn Inactive khi còn lịch lái thử tương lai, qua hợp đồng của Leads (không FK).</summary>
public class ShowroomInactiveGuardTests
{
    private sealed class FakeCounter : IUpcomingTestDriveCounter
    {
        private readonly int _count;
        public Guid? SeenShowroomId;
        public DateTime? SeenNow;
        public int Calls;

        public FakeCounter(int count) => _count = count;

        public Task<int> CountAsync(Guid showroomId, DateTime nowUtc)
        {
            Calls++;
            SeenShowroomId = showroomId;
            SeenNow = nowUtc;
            return Task.FromResult(_count);
        }
    }

    private static Showroom NewShowroom(ShowroomStatus status = ShowroomStatus.Active) =>
        new(Guid.NewGuid(), ShowroomTests.Input(), status);

    private static readonly DateTime Now = new(2026, 12, 1, 3, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task Upcoming_test_drives_keep_showroom_active_with_422_and_count()
    {
        var showroom = NewShowroom();
        var manager = new ShowroomStatusManager(new FakeCounter(3));

        var ex = await Should.ThrowAsync<BusinessException>(() => manager.ChangeStatusAsync(showroom, ShowroomStatus.Inactive, Now));

        ex.Code.ShouldBe(ShowroomErrorCodes.HasUpcomingTestDrives);
        ex.Data["upcomingTestDriveCount"].ShouldBe(3);
        showroom.Status.ShouldBe(ShowroomStatus.Active);
    }

    [Fact]
    public async Task No_upcoming_test_drives_allows_inactive()
    {
        var showroom = NewShowroom();
        var counter = new FakeCounter(0);

        await new ShowroomStatusManager(counter).ChangeStatusAsync(showroom, ShowroomStatus.Inactive, Now);

        showroom.Status.ShouldBe(ShowroomStatus.Inactive);
        counter.SeenShowroomId.ShouldBe(showroom.Id);
        counter.SeenNow.ShouldBe(Now);
    }

    [Fact]
    public async Task Activating_never_consults_the_counter()
    {
        var showroom = NewShowroom(ShowroomStatus.Inactive);
        var counter = new FakeCounter(5);

        await new ShowroomStatusManager(counter).ChangeStatusAsync(showroom, ShowroomStatus.Active, Now);

        showroom.Status.ShouldBe(ShowroomStatus.Active);
        counter.Calls.ShouldBe(0);
    }

    [Fact]
    public async Task Already_inactive_stays_inactive_without_counting()
    {
        var showroom = NewShowroom(ShowroomStatus.Inactive);
        var counter = new FakeCounter(5);

        await new ShowroomStatusManager(counter).ChangeStatusAsync(showroom, ShowroomStatus.Inactive, Now);

        showroom.Status.ShouldBe(ShowroomStatus.Inactive);
        counter.Calls.ShouldBe(0);
    }
}