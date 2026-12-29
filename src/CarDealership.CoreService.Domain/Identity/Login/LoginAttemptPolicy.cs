using System;
using System.Collections.Generic;
using System.Linq;

namespace CarDealership.CoreService.Identity.Login;

/// <summary>Một lần đăng nhập đã xảy ra (thời điểm UTC, đúng/sai mật khẩu). Giá trị thuần, không dính DB.</summary>
public readonly record struct LoginAttemptEntry(DateTime AttemptedAt, bool Succeeded);

/// <summary>Kết quả đánh giá tại một thời điểm.</summary>
/// <param name="IsLocked">Tài khoản đang bị khóa: MỌI lần đăng nhập, kể cả đúng mật khẩu, phải bị từ chối.</param>
/// <param name="LockedUntil">Thời điểm hết khóa (UTC) khi <paramref name="IsLocked"/>; ngược lại null.</param>
/// <param name="ConsecutiveFailures">Số lần sai liên tiếp đang được tính (0–4), chưa gồm lần đã gây khóa.</param>
public readonly record struct LoginDecision(bool IsLocked, DateTime? LockedUntil, int ConsecutiveFailures);

/// <summary>
/// Hàm THUẦN quyết định khóa đăng nhập (thời gian vào qua <c>now</c> để test được; không dùng lockout của ASP.NET Identity). Sai 5 lần liên tiếp trong ≤ 15 phút thì khóa 15 phút kể từ lần sai thứ 5.
/// Đúng mật khẩu khi không khóa đặt lại bộ đếm; lần đăng nhập TRONG thời gian khóa bị bỏ qua hoàn toàn, hết khóa thì đếm lại từ 0.
/// </summary>
public static class LoginAttemptPolicy
{
    public const int MaxConsecutiveFailures = 5;
    public static readonly TimeSpan FailureWindow = TimeSpan.FromMinutes(15);
    public static readonly TimeSpan LockDuration = TimeSpan.FromMinutes(15);

    public static LoginDecision Evaluate(IEnumerable<LoginAttemptEntry> history, DateTime now)
    {
        ArgumentNullException.ThrowIfNull(history);
        EnsureUtc(now, nameof(now));

        var ordered = history.OrderBy(a => a.AttemptedAt).ToList();
        var failures = new List<DateTime>();
        DateTime? lockedUntil = null;

        foreach (var attempt in ordered)
        {
            EnsureUtc(attempt.AttemptedAt, nameof(history));
            if (attempt.AttemptedAt > now)
            {
                throw new ArgumentException("Lịch sử có lần đăng nhập sau thời điểm đánh giá.", nameof(history));
            }

            if (lockedUntil.HasValue)
            {
                if (attempt.AttemptedAt < lockedUntil.Value)
                {
                    continue;   // đang khóa: bỏ qua
                }

                lockedUntil = null;   // đã hết khóa: đếm lại từ 0
                failures.Clear();
            }

            if (attempt.Succeeded)
            {
                failures.Clear();
                continue;
            }

            failures.Add(attempt.AttemptedAt);
            // Cửa sổ trượt: bỏ các lần sai cũ hơn 15 phút so với lần sai mới nhất.
            while (failures.Count > 0 && failures[^1] - failures[0] > FailureWindow)
            {
                failures.RemoveAt(0);
            }

            if (failures.Count == MaxConsecutiveFailures)
            {
                lockedUntil = failures[^1] + LockDuration;
                failures.Clear();
            }
        }

        if (lockedUntil.HasValue && now < lockedUntil.Value)
        {
            return new LoginDecision(true, lockedUntil, 0);
        }

        // Khóa đã hết hạn tại `now`: bộ đếm về 0.
        return new LoginDecision(false, null, lockedUntil.HasValue ? 0 : failures.Count);
    }

    private static void EnsureUtc(DateTime value, string name)
    {
        if (value.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException("Thời điểm phải là UTC.", name);
        }
    }
}
