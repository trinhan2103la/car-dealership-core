using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CarDealership.CoreService.Leads;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Users;

namespace CarDealership.CoreService.Showrooms;

/// <summary>
/// Áp Showroom_Scope của Admin_User hiện tại lên Lead và Test_Drive (Req 12.8, 12.9, 13.10, 15.8). User CÓ scope chỉ thấy
/// Lead thuộc scope cộng Lead không gắn Showroom; user không có scope (SuperAdmin...) thấy tất cả. Lead ngoài scope bị coi như
/// không tồn tại (404 giống hệt), kể cả khi đọc, đổi trạng thái hay ghi chú, để không lộ sự tồn tại của Lead.
/// </summary>
public class ShowroomScopeFilter : ITransientDependency
{
    private readonly IShowroomLookup _showrooms;
    private readonly ICurrentUser _currentUser;

    public ShowroomScopeFilter(IShowroomLookup showrooms, ICurrentUser currentUser)
    {
        _showrooms = showrooms;
        _currentUser = currentUser;
    }

    /// <summary>Null = không giới hạn (user không có scope).</summary>
    public async Task<IReadOnlyList<Guid>?> GetScopeAsync()
    {
        if (_currentUser.Id is not { } userId)
        {
            return null;
        }

        var scope = await _showrooms.GetScopeAsync(userId);
        return scope.Count == 0 ? null : scope;
    }

    public static IQueryable<Lead> Apply(IQueryable<Lead> query, IReadOnlyList<Guid>? scope) =>
        scope is null ? query : query.Where(l => l.ShowroomId == null || scope.Contains(l.ShowroomId.Value));

    public static bool IsVisible(Lead lead, IReadOnlyList<Guid>? scope) =>
        scope is null || lead.ShowroomId is null || scope.Contains(lead.ShowroomId.Value);

    /// <summary>Ném 404 (<see cref="EntityNotFoundException"/>) nếu Lead ngoài scope.</summary>
    public static void EnsureVisible(Lead lead, IReadOnlyList<Guid>? scope)
    {
        if (!IsVisible(lead, scope))
        {
            throw new EntityNotFoundException(typeof(Lead), lead.Id);
        }
    }
}