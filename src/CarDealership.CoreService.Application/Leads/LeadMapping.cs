using System;
using System.Collections.Generic;
using System.Linq;

namespace CarDealership.CoreService.Leads;

internal static class LeadMapping
{
    public static LeadListItemDto ToListItem(Lead l) => new()
    {
        Id = l.Id,
        ReferenceCode = l.ReferenceCode,
        Type = l.Type,
        Status = l.Status,
        FullName = l.FullName,
        PhoneMasked = ContactMasker.MaskPhone(l.PhoneNormalized),
        EmailMasked = ContactMasker.MaskEmail(l.Email),
        CarModelId = l.CarModelId,
        ShowroomId = l.ShowroomId,
        IsPossibleDuplicate = l.IsPossibleDuplicate,
        PreferredAt = l.PreferredAt,
        ConfirmedSlotAt = l.ConfirmedSlotAt,
        CreationTime = l.CreationTime,
    };

    public static IReadOnlyList<LeadStatus> AllowedTargets(Lead l) =>
        l.Type == LeadType.TestDrive ? TestDriveStateMachine.AllowedTargets(l.Status) : LeadStateMachine.AllowedTargets(l.Status);

    public static LeadDetailDto ToDetail(Lead l, IEnumerable<LeadHistoryDto> history, IEnumerable<RelatedLeadDto> related) => new()
    {
        Id = l.Id,
        ReferenceCode = l.ReferenceCode,
        Type = l.Type,
        Status = l.Status,
        FullName = l.FullName,
        Phone = l.PhoneNormalized,
        Email = l.Email,
        Message = l.Message,
        CarModelId = l.CarModelId,
        ShowroomId = l.ShowroomId,
        ConsentAt = l.ConsentAt,
        ConsentVersion = l.ConsentVersion,
        IsPossibleDuplicate = l.IsPossibleDuplicate,
        DuplicateOfId = l.DuplicateOfId,
        PreferredAt = l.PreferredAt,
        ConfirmedSlotAt = l.ConfirmedSlotAt,
        RegisteredAt = l.RegisteredAt,
        ConfirmedAt = l.ConfirmedAt,
        CompletedAt = l.CompletedAt,
        CancelledAt = l.CancelledAt,
        CancelSource = l.CancelSource,
        IsDemo = l.IsDemo,
        ConcurrencyStamp = l.ConcurrencyStamp,
        CreationTime = l.CreationTime,
        AllowedTargets = AllowedTargets(l).ToList(),
        History = history.ToList(),
        Related = related.ToList(),
    };

    public static RelatedLeadDto ToRelated(Lead l) => new()
    {
        Id = l.Id,
        ReferenceCode = l.ReferenceCode,
        Type = l.Type,
        Status = l.Status,
        CreationTime = l.CreationTime,
    };

    public static IReadOnlyDictionary<string, object?> Snapshot(Lead l, string? reason = null) => new Dictionary<string, object?>
    {
        ["status"] = l.Status.ToString(),
        ["reason"] = reason,
        ["confirmedSlotAt"] = l.ConfirmedSlotAt,
        ["cancelSource"] = l.CancelSource?.ToString(),
    };
}