using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CarDealership.CoreService.Identity.Login;
using CarDealership.CoreService.Identity.Sessions;
using Microsoft.AspNetCore.Identity;
using Volo.Abp.Auditing;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;
using Volo.Abp.PermissionManagement;
using Volo.Abp.Uow;
using AbpIdentityUser = Volo.Abp.Identity.IdentityUser;

namespace CarDealership.CoreService.Identity;

/// <summary>Đăng nhập (áp <see cref="LoginAttemptPolicy"/>), refresh (xoay vòng + grace 20 s + phát hiện dùng lại) và revoke.</summary>
[DisableAuditing]
public class SessionAppService : CoreServiceAppService, ISessionAppService
{
    private static readonly TimeSpan HistoryWindow = TimeSpan.FromHours(1);

    private const int GateCount = 64;
    private static readonly SemaphoreSlim[] Gates =
        Enumerable.Range(0, GateCount).Select(_ => new SemaphoreSlim(1, 1)).ToArray();

    private static readonly SemaphoreSlim[] RefreshGates =
        Enumerable.Range(0, GateCount).Select(_ => new SemaphoreSlim(1, 1)).ToArray();

    private static readonly Lazy<string> DummyHash = new(() =>
        new PasswordHasher<AbpIdentityUser>().HashPassword(
            new AbpIdentityUser(Guid.NewGuid(), "dummy", "dummy@example.invalid"),
            Guid.NewGuid().ToString("N") + "Aa1!"));

    private readonly IdentityUserManager _userManager;
    private readonly IPasswordHasher<AbpIdentityUser> _passwordHasher;
    private readonly IRepository<LoginAttempt, Guid> _attempts;
    private readonly IRepository<AdminSession, Guid> _sessions;
    private readonly IPermissionManager _permissionManager;
    private readonly ISecurityEventWriter _events;
    private readonly SessionResolver _resolver;

    public SessionAppService(
        IdentityUserManager userManager,
        IPasswordHasher<AbpIdentityUser> passwordHasher,
        IRepository<LoginAttempt, Guid> attempts,
        IRepository<AdminSession, Guid> sessions,
        IPermissionManager permissionManager,
        ISecurityEventWriter events,
        SessionResolver resolver)
    {
        _userManager = userManager;
        _passwordHasher = passwordHasher;
        _attempts = attempts;
        _sessions = sessions;
        _permissionManager = permissionManager;
        _events = events;
        _resolver = resolver;
    }

    public virtual async Task<LoginResultDto?> LoginAsync(LoginInput input)
    {
        ArgumentNullException.ThrowIfNull(input);

        var email = input.Email.Trim();
        var normalized = LoginEmail.Normalize(email);

        var gate = Gates[(uint)normalized.GetHashCode() % GateCount];
        await gate.WaitAsync();
        try
        {
            return await LoginCoreAsync(email, normalized, input.Password);
        }
        finally
        {
            gate.Release();
        }
    }

    public virtual async Task<LoginResultDto?> RefreshAsync(string? refreshToken)
    {
        if (!SessionToken.IsWellFormed(refreshToken))
        {
            return null;
        }

        var hash = SessionToken.Hash(refreshToken!);

        // Hai request cùng một refresh token phải chạy tuần tự: request sau rơi vào grace thay vì cả hai cùng xoay (đăng xuất oan). Giả định MỘT instance.
        var gate = RefreshGates[BitConverter.ToUInt32(hash, 0) % GateCount];
        await gate.WaitAsync();
        try
        {
            return await RefreshCoreAsync(hash);
        }
        finally
        {
            gate.Release();
        }
    }

    public virtual async Task<bool> RevokeAsync(string? refreshToken)
    {
        if (!SessionToken.IsWellFormed(refreshToken))
        {
            return false;
        }

        var hash = SessionToken.Hash(refreshToken!);
        var now = Clock.Now;

        using var uow = UnitOfWorkManager.Begin(requiresNew: true, isTransactional: true);

        var session = await _resolver.FindByRefreshTokenAsync(hash);
        if (session is null || session.Match(hash, now) == RefreshTokenMatch.None || !session.IsActiveAt(now))
        {
            return false;   // không hoàn tất UoW: không ghi gì
        }

        var user = await _userManager.FindByIdAsync(session.UserId.ToString());

        session.Revoke(now, SessionRevokeReasons.Logout);
        await _sessions.UpdateAsync(session, autoSave: true);
        await _events.WriteAsync(SecurityEventActions.Logout, user?.Email, session.UserId, reason: null);
        await uow.CompleteAsync();

        return true;
    }

    public virtual async Task<CurrentSessionDto?> GetCurrentAsync(Guid? sessionId, Guid? userId)
    {
        var resolved = await _resolver.ResolveAsync(sessionId, userId);
        if (resolved is null)
        {
            return null;
        }

        var user = await _userManager.FindByIdAsync(resolved.UserId.ToString());
        if (user is null)
        {
            return null;
        }

        var roles = (await _userManager.GetRolesAsync(user)).OrderBy(r => r, StringComparer.Ordinal).ToList();

        return new CurrentSessionDto
        {
            SessionId = resolved.SessionId,
            UserId = user.Id,
            Email = user.Email,
            Roles = roles,
            Permissions = await GetPermissionsAsync(roles)
        };
    }

    private async Task<LoginResultDto?> RefreshCoreAsync(byte[] hash)
    {
        var now = Clock.Now;

        using var uow = UnitOfWorkManager.Begin(requiresNew: true, isTransactional: true);

        var session = await _resolver.FindByRefreshTokenAsync(hash);
        if (session is null)
        {
            return null;
        }

        var match = session.Match(hash, now);
        if (match == RefreshTokenMatch.None)
        {
            return null;
        }

        if (match == RefreshTokenMatch.Reused)
        {
            // Token đã thay bị trình lại ngoài grace: không phân biệt được kẻ gian hay chủ thật nên thu hồi CẢ family (RFC 9700 §4.14.2).
            if (!session.IsRevoked)
            {
                var owner = await _userManager.FindByIdAsync(session.UserId.ToString());
                session.Revoke(now, SessionRevokeReasons.RefreshTokenReuse);
                await _sessions.UpdateAsync(session, autoSave: true);
                await _events.WriteAsync(SecurityEventActions.RefreshTokenReuse, owner?.Email, session.UserId, reason: null);
                await uow.CompleteAsync();
            }

            return null;
        }

        if (!session.IsActiveAt(now))
        {
            return null;   // hết hạn idle/tuyệt đối hoặc đã thu hồi: không ghi gì
        }

        var user = await _userManager.FindByIdAsync(session.UserId.ToString());
        if (user is null || !user.IsActive)
        {
            await _resolver.RevokeInactiveAsync(session.UserId, user?.Email, now);
            await uow.CompleteAsync();
            return null;
        }

        string? newToken = null;
        if (match == RefreshTokenMatch.Current)
        {
            newToken = SessionToken.Generate();
            session.Rotate(SessionToken.Hash(newToken), now);
            await _sessions.UpdateAsync(session, autoSave: true);
        }

        // PreviousWithinGrace: không ghi gì, không phát token mới. Trình duyệt đã nhận token mới từ request vừa xoay.
        await uow.CompleteAsync();

        return await BuildResultAsync(user, session, newToken);
    }

    private async Task<LoginResultDto> BuildResultAsync(AbpIdentityUser user, AdminSession session, string? refreshToken)
    {
        var roles = (await _userManager.GetRolesAsync(user)).OrderBy(r => r, StringComparer.Ordinal).ToList();

        return new LoginResultDto
        {
            RefreshToken = refreshToken,
            SessionId = session.Id,
            SessionExpiresAt = session.AbsoluteExpiresAt,
            UserId = user.Id,
            Email = user.Email,
            Roles = roles,
            Permissions = await GetPermissionsAsync(roles)
        };
    }

    private async Task<LoginResultDto?> LoginCoreAsync(string email, string normalized, string password)
    {
        var now = Clock.Now;

        var history = await LoadHistoryAsync(normalized, now);
        var before = LoginAttemptPolicy.Evaluate(history, now);

        var user = await _userManager.FindByEmailAsync(email);

        string? failure = null;
        if (user is null)
        {
            failure = LoginFailureReasons.UnknownUser;
        }
        else if (before.IsLocked)
        {
            failure = LoginFailureReasons.Locked;
        }

        bool passwordOk;
        if (failure is null)
        {
            passwordOk = await _userManager.CheckPasswordAsync(user!, password);
            if (!passwordOk)
            {
                failure = LoginFailureReasons.InvalidPassword;
            }
            else if (!user!.IsActive)
            {
                failure = LoginFailureReasons.Inactive;
            }
        }
        else
        {
            // Không có hash thật để kiểm (hoặc đang khóa): vẫn tốn cùng thời gian băm.
            _passwordHasher.VerifyHashedPassword(null!, DummyHash.Value, password);
        }

        return failure is null
            ? await CompleteSuccessAsync(user!, normalized, now)
            : await CompleteFailureAsync(user, email, normalized, now, history, before, failure);
    }

    private async Task<List<LoginAttemptEntry>> LoadHistoryAsync(string normalized, DateTime now)
    {
        var since = now - HistoryWindow;
        var query = (await _attempts.GetQueryableAsync())
            .Where(a => a.NormalizedEmail == normalized && a.AttemptedAt >= since);
        var rows = await AsyncExecuter.ToListAsync(query);
        return rows.Select(r => r.ToEntry()).ToList();
    }

    private async Task<LoginResultDto?> CompleteSuccessAsync(AbpIdentityUser user, string normalized, DateTime now)
    {
        var token = SessionToken.Generate();
        var session = new AdminSession(GuidGenerator.Create(), SessionToken.Hash(token), user.Id, now);

        using (var uow = UnitOfWorkManager.Begin(requiresNew: true, isTransactional: true))
        {
            await _attempts.InsertAsync(
                new LoginAttempt(GuidGenerator.Create(), normalized, user.Id, true, now), autoSave: true);
            await _sessions.InsertAsync(session, autoSave: true);
            await _events.WriteAsync(SecurityEventActions.LoginSucceeded, user.Email, user.Id, reason: null);
            await uow.CompleteAsync();
        }

        return await BuildResultAsync(user, session, token);
    }

    private async Task<LoginResultDto?> CompleteFailureAsync(
        AbpIdentityUser? user,
        string email,
        string normalized,
        DateTime now,
        List<LoginAttemptEntry> history,
        LoginDecision before,
        string reason)
    {
        // Lần này (kể cả lần bị từ chối vì đang khóa) ghi succeeded=false; policy tự bỏ qua các lần trong thời gian khóa.
        var entry = new LoginAttemptEntry(now, false);
        var after = LoginAttemptPolicy.Evaluate(history.Append(entry), now);
        var causedLock = !before.IsLocked && after.IsLocked;

        using (var uow = UnitOfWorkManager.Begin(requiresNew: true, isTransactional: true))
        {
            await _attempts.InsertAsync(
                new LoginAttempt(GuidGenerator.Create(), normalized, user?.Id, false, now), autoSave: true);
            await _events.WriteAsync(SecurityEventActions.LoginFailed, email, user?.Id, reason);
            if (causedLock)
            {
                await _events.WriteAsync(SecurityEventActions.AccountLockedOut, email, user?.Id, reason: null);
            }

            await uow.CompleteAsync();
        }

        return null;
    }

    private async Task<List<string>> GetPermissionsAsync(IEnumerable<string> roles)
    {
        var granted = new HashSet<string>(StringComparer.Ordinal);
        foreach (var role in roles)
        {
            var all = await _permissionManager.GetAllAsync(RolePermissionValueProvider.ProviderName, role);
            foreach (var permission in all.Where(p => p.IsGranted))
            {
                granted.Add(permission.Name);
            }
        }

        return granted.OrderBy(p => p, StringComparer.Ordinal).ToList();
    }
}
