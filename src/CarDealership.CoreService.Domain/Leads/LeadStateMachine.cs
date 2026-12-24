using System.Collections.Generic;
using System.Linq;

namespace CarDealership.CoreService.Leads;

/// <summary>
/// Đúng 5 chuyển trạng thái của Consultation_Request và Showroom_Contact (Req 12.1), khai báo dạng DỮ LIỆU. Closed và Spam là
/// trạng thái kết thúc (Req 12.2); chuyển sang chính trạng thái hiện tại bị từ chối (Req 12.3).
/// </summary>
public static class LeadStateMachine
{
    private static readonly IReadOnlySet<(LeadStatus From, LeadStatus To)> Allowed = new HashSet<(LeadStatus, LeadStatus)>
    {
        (LeadStatus.New, LeadStatus.Contacted),
        (LeadStatus.New, LeadStatus.Closed),
        (LeadStatus.New, LeadStatus.Spam),
        (LeadStatus.Contacted, LeadStatus.Closed),
        (LeadStatus.Contacted, LeadStatus.Spam),
    };

    public static int AllowedTransitionCount => Allowed.Count;

    public static bool IsAllowed(LeadStatus from, LeadStatus to) => Allowed.Contains((from, to));

    public static IReadOnlyList<LeadStatus> AllowedTargets(LeadStatus from) =>
        Allowed.Where(t => t.From == from).Select(t => t.To).OrderBy(s => s).ToList();

    public static bool IsTerminal(LeadStatus status) => AllowedTargets(status).Count == 0;

    /// <summary>Chuyển sang Closed/Spam bắt buộc có lý do 5–500 ký tự (Req 12.4).</summary>
    public static bool RequiresReason(LeadStatus target) => target is LeadStatus.Closed or LeadStatus.Spam;
}

/// <summary>Đúng 4 chuyển trạng thái của Test_Drive_Appointment (Req 13.1); Completed và Cancelled là kết thúc (Req 13.8).</summary>
public static class TestDriveStateMachine
{
    private static readonly IReadOnlySet<(LeadStatus From, LeadStatus To)> Allowed = new HashSet<(LeadStatus, LeadStatus)>
    {
        (LeadStatus.Registered, LeadStatus.Confirmed),
        (LeadStatus.Registered, LeadStatus.Cancelled),
        (LeadStatus.Confirmed, LeadStatus.Completed),
        (LeadStatus.Confirmed, LeadStatus.Cancelled),
    };

    public static int AllowedTransitionCount => Allowed.Count;

    public static bool IsAllowed(LeadStatus from, LeadStatus to) => Allowed.Contains((from, to));

    public static IReadOnlyList<LeadStatus> AllowedTargets(LeadStatus from) =>
        Allowed.Where(t => t.From == from).Select(t => t.To).OrderBy(s => s).ToList();

    public static bool IsTerminal(LeadStatus status) => AllowedTargets(status).Count == 0;
}