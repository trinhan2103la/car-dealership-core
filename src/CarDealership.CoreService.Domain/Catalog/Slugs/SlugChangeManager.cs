using System;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Domain.Services;

namespace CarDealership.CoreService.Catalog.Slugs;

/// <summary>
/// Quản lý lịch sử Slug khi đổi Slug (Req 8.13, 3.9), ghi trong cùng UoW.
/// Slug Brand duy nhất toàn hệ thống; Slug CarModel duy nhất trong Brand.
/// </summary>
public class SlugChangeManager : DomainService
{
    private readonly IRepository<SlugHistory, Guid> _history;

    public SlugChangeManager(IRepository<SlugHistory, Guid> history)
    {
        _history = history;
    }

    /// <summary>
    /// Slug MỚI không được trùng Slug CŨ của entity KHÁC trong cùng phạm vi, nếu không URL cũ bị "chiếm" (409); lấy lại Slug cũ của chính mình thì được.
    /// </summary>
    public async Task EnsureAvailableAsync(string entityType, Guid entityId, Guid scopeId, string newSlug)
    {
        var taken = await _history.AnyAsync(h =>
            h.EntityType == entityType
            && h.ScopeId == scopeId
            && h.OldSlug == newSlug
            && h.EntityId != entityId);

        if (taken)
        {
            throw CatalogExceptions.Duplicate("slug");
        }
    }

    /// <summary>
    /// Ghi nhận <paramref name="oldSlug"/> sau khi đổi sang <paramref name="newSlug"/>; nếu lấy lại một Slug cũ của mình thì xóa dòng lịch sử đó.
    /// </summary>
    public async Task RecordChangeAsync(
        string entityType, Guid entityId, Guid scopeId, string oldSlug, string newSlug, DateTime nowUtc)
    {
        var reclaimed = await _history.GetListAsync(h =>
            h.EntityType == entityType
            && h.ScopeId == scopeId
            && h.OldSlug == newSlug
            && h.EntityId == entityId);

        if (reclaimed.Count > 0)
        {
            await _history.DeleteManyAsync(reclaimed, autoSave: true);
        }

        var exists = await _history.AnyAsync(h =>
            h.EntityType == entityType && h.ScopeId == scopeId && h.OldSlug == oldSlug);

        if (!exists)
        {
            await _history.InsertAsync(
                new SlugHistory(GuidGenerator.Create(), entityType, entityId, scopeId, oldSlug, nowUtc),
                autoSave: true);
        }
    }
}
