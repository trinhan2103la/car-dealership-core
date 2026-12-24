using System;
using Volo.Abp.Domain.Entities;

namespace CarDealership.CoreService.Leads;

/// <summary>
/// Bảng <c>led_lead_history</c>: một dòng cho mỗi lần đổi trạng thái hoặc ghi chú của Lead (Req 12.6). Chỉ thêm, không sửa,
/// không xóa, nên không có setter công khai. <see cref="ActorId"/> không FK (khác module); null khi do hệ thống.
/// </summary>
public class LeadHistory : Entity<Guid>
{
    public Guid LeadId { get; private set; }
    public Guid? ActorId { get; private set; }
    public LeadStatus? FromStatus { get; private set; }
    public LeadStatus? ToStatus { get; private set; }

    /// <summary>Lý do (5–500) khi đóng/spam, lý do hủy (1–500), hoặc nội dung ghi chú (1–2000).</summary>
    public string? Note { get; private set; }

    public DateTime CreatedAt { get; private set; }

    private LeadHistory()
    {
        // EF Core
    }

    public LeadHistory(Guid id, Guid leadId, Guid? actorId, LeadStatus? from, LeadStatus? to, string? note, DateTime createdAtUtc)
        : base(id)
    {
        if (createdAtUtc.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException("Thời điểm phải là UTC.", nameof(createdAtUtc));
        }

        LeadId = leadId;
        ActorId = actorId;
        FromStatus = from;
        ToStatus = to;
        Note = note;
        CreatedAt = new DateTime(createdAtUtc.Ticks - createdAtUtc.Ticks % 10, DateTimeKind.Utc);
    }

    public static LeadHistory Transition(Guid id, Guid leadId, Guid? actorId, LeadStatus from, LeadStatus to, string? note, DateTime nowUtc) =>
        new(id, leadId, actorId, from, to, note, nowUtc);

    public static LeadHistory NoteAdded(Guid id, Guid leadId, Guid? actorId, string note, DateTime nowUtc) =>
        new(id, leadId, actorId, null, null, note, nowUtc);
}