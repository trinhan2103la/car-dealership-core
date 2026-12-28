using System;
using Volo.Abp.Domain.Entities;

namespace CarDealership.CoreService.Analytics;

/// <summary>
/// Bảng <c>ana_events</c>: một sự kiện đo lường thô (raw). Khóa <c>bigint identity</c> vì ghi nhiều.
/// Cố ý KHÔNG có cột IP, User-Agent hay thông tin cá nhân (Req 18.6): chỉ visitor id ẩn danh, path đã bỏ query,
/// domain nguồn, loại thiết bị. <c>car_model_id</c> không FK (khác module; raw bị retention xóa độc lập).
/// </summary>
public class AnalyticsEvent : Entity<long>
{
    public const string PageView = "page_view";
    public const string CarDetailView = "car_detail_view";

    public const int MaxPathLength = 512;
    public const int MaxReferrerDomainLength = 253;

    public string Type { get; set; } = PageView;
    public Guid VisitorId { get; set; }
    public string Path { get; set; } = string.Empty;
    public Guid? CarModelId { get; set; }
    public string ReferrerDomain { get; set; } = string.Empty;
    public string Device { get; set; } = "desktop";
    public DateTime ClientAt { get; set; }
    public DateTime ReceivedAt { get; set; }
    public bool IsDemo { get; set; }
}