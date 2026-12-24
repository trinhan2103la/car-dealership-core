using System;
using Volo.Abp.Timing;

namespace CarDealership.CoreService;

/// <summary>
/// Đồng hồ chỉnh được cho test (24 giờ duplicate, cửa sổ lái thử, timestamp). Mặc định theo giờ thật; <see cref="Fixed"/> có giá trị
/// thì đứng yên ở đó. Singleton dùng chung nên mỗi test nên đặt lại bằng <see cref="Reset"/>.
/// </summary>
public sealed class FakeClock : IClock
{
    private DateTime? _fixed;

    public DateTime Now => _fixed ?? DateTime.UtcNow;

    public DateTimeKind Kind => DateTimeKind.Utc;

    public bool SupportsMultipleTimezone => false;

    public void Set(DateTime utc) => _fixed = DateTime.SpecifyKind(utc, DateTimeKind.Utc);

    public void Advance(TimeSpan by) => _fixed = (_fixed ?? DateTime.UtcNow) + by;

    public void Reset() => _fixed = null;

    public DateTime Normalize(DateTime dateTime) => dateTime.Kind switch
    {
        DateTimeKind.Local => dateTime.ToUniversalTime(),
        DateTimeKind.Unspecified => DateTime.SpecifyKind(dateTime, DateTimeKind.Utc),
        _ => dateTime,
    };

    public DateTime ConvertToUserTime(DateTime utcDateTime) => utcDateTime;

    public DateTimeOffset ConvertToUserTime(DateTimeOffset dateTimeOffset) => dateTimeOffset;

    public DateTime ConvertToUtc(DateTime dateTime) => Normalize(dateTime);
}