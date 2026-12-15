using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;

namespace CarDealership.CoreService.Showrooms;

/// <summary>
/// Hợp đồng Showrooms → module khác (Leads ở P6): tra Showroom và Showroom_Scope, không lộ entity (Req 28.8).
/// </summary>
public class ShowroomLookup : IShowroomLookup, ITransientDependency
{
    private readonly IRepository<Showroom, Guid> _showrooms;
    private readonly IRepository<UserShowroom> _scopes;

    public ShowroomLookup(IRepository<Showroom, Guid> showrooms, IRepository<UserShowroom> scopes)
    {
        _showrooms = showrooms;
        _scopes = scopes;
    }

    public async Task<ShowroomLookupItem?> FindAsync(Guid showroomId)
    {
        var showroom = await _showrooms.FindAsync(showroomId);
        return showroom is null ? null : ToItem(showroom);
    }

    public async Task<IReadOnlyList<Guid>> GetScopeAsync(Guid userId)
    {
        var rows = await _scopes.GetListAsync(x => x.UserId == userId);
        return ShowroomMapping.SortedIds(rows.Select(r => r.ShowroomId));
    }

    public async Task<IReadOnlyList<ShowroomLookupItem>> GetActiveAsync()
    {
        var active = await _showrooms.GetListAsync(s => s.Status == ShowroomStatus.Active);
        return active
            .OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(s => s.Id)
            .Select(ToItem)
            .ToList();
    }

    private static ShowroomLookupItem ToItem(Showroom s) =>
        new(s.Id, s.Name, s.Status == ShowroomStatus.Active, ShowroomMapping.ToDto(s.OpeningHours));
}