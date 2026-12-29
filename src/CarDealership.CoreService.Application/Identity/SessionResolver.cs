using System;
using System.Linq;
using System.Threading.Tasks;
using CarDealership.CoreService.Identity.Sessions;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;
using Volo.Abp.Linq;
using Volo.Abp.Timing;
using Volo.Abp.Uow;

namespace CarDealership.CoreService.Identity;

/// <summary>
/// Tra phiên theo claim <c>sid</c> + <c>sub</c> bằng khóa chính, không ghi gì khi thành công; phiên thu hồi/hết hạn/user Inactive → null, hiệu lực NGAY dù access token còn hạn.
/// </summary>
public class SessionResolver : ISessionResolver, ITransientDependency
{
    private readonly IRepository<AdminSession, Guid> _sessions;
    private readonly IAsyncQueryableExecuter _executer;
    private readonly IdentityUserManager _userManager;
    private readonly SessionRevocation _revocation;
    private readonly ISecurityEventWriter _events;
    private readonly IUnitOfWorkManager _unitOfWorkManager;
    private readonly IClock _clock;

    public SessionResolver(
        IRepository<AdminSession, Guid> sessions,
        IAsyncQueryableExecuter executer,
        IdentityUserManager userManager,
        SessionRevocation revocation,
        ISecurityEventWriter events,
        IUnitOfWorkManager unitOfWorkManager,
        IClock clock)
    {
        _sessions = sessions;
        _executer = executer;
        _userManager = userManager;
        _revocation = revocation;
        _events = events;
        _unitOfWorkManager = unitOfWorkManager;
        _clock = clock;
    }

    public async Task<ResolvedAdminSession?> ResolveAsync(Guid? sessionId, Guid? userId)
    {
        if (sessionId is null || userId is null || sessionId == Guid.Empty || userId == Guid.Empty)
        {
            return null;
        }

        var now = _clock.Now;

        using var uow = _unitOfWorkManager.Begin(requiresNew: true, isTransactional: true);

        var query = (await _sessions.GetQueryableAsync()).Where(s => s.Id == sessionId.Value);
        var session = await _executer.FirstOrDefaultAsync(query);
        if (session is null || session.UserId != userId.Value || !session.IsActiveAt(now))
        {
            return null;   // không hoàn tất UoW: không ghi gì
        }

        var user = await _userManager.FindByIdAsync(session.UserId.ToString());
        if (user is null || !user.IsActive)
        {
            await RevokeInactiveAsync(session.UserId, user?.Email, now);
            await uow.CompleteAsync();
            return null;
        }

        return new ResolvedAdminSession(session.Id, user.Id, user.Email);
    }

    /// <summary>Thu hồi mọi phiên của user Inactive + ghi security event. Gọi trong UoW của người gọi.</summary>
    internal async Task RevokeInactiveAsync(Guid userId, string? email, DateTime now)
    {
        var revoked = await _revocation.RevokeAllAsync(userId, now, SessionRevokeReasons.UserInactive);
        await _events.WriteAsync(SecurityEventActions.SessionsRevoked, email, userId,
            revoked > 0 ? "UserInactive" : "UserInactiveNoActiveSession");
    }

    /// <summary>Tìm family theo hash của refresh token hiện hành HOẶC token vừa bị thay (trong UoW hiện tại, entity được theo dõi).</summary>
    internal async Task<AdminSession?> FindByRefreshTokenAsync(byte[] hash)
    {
        var query = (await _sessions.GetQueryableAsync())
            .Where(s => s.TokenHash == hash || s.PreviousTokenHash == hash);
        return await _executer.FirstOrDefaultAsync(query);
    }
}
