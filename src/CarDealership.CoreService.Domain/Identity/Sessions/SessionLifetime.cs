using System;

namespace CarDealership.CoreService.Identity.Sessions;

/// <summary>
/// Thời hạn của MỘT phiên (= một family refresh token), hàm thuần: idle 3 ngày không refresh thì hết hạn, tuyệt đối 7 ngày kể từ lúc đăng nhập.
/// Grace 20 giây: refresh token VỪA bị thay vẫn được chấp nhận (không xoay) để hai tab refresh cùng lúc không bị coi là đánh cắp. Biên: ĐÚNG bằng giới hạn là hết hạn.
/// </summary>
public static class SessionLifetime
{
    public static readonly TimeSpan IdleTimeout = TimeSpan.FromDays(3);
    public static readonly TimeSpan AbsoluteLifetime = TimeSpan.FromDays(7);
    public static readonly TimeSpan ReuseGrace = TimeSpan.FromSeconds(20);

    public static bool IsWithinIdleTimeout(DateTime lastSeenUtc, DateTime nowUtc) =>
        nowUtc - lastSeenUtc < IdleTimeout;

    public static bool IsWithinAbsoluteLifetime(DateTime createdUtc, DateTime nowUtc) =>
        nowUtc - createdUtc < AbsoluteLifetime;

    public static bool IsWithinReuseGrace(DateTime rotatedUtc, DateTime nowUtc) =>
        nowUtc - rotatedUtc < ReuseGrace;
}
