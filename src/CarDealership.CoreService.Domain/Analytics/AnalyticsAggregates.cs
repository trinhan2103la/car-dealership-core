using System;
using Volo.Abp.Domain.Entities;

namespace CarDealership.CoreService.Analytics;

/// <summary>
/// Các bảng aggregate theo ngày (<c>ana_daily_*</c>). Khóa chính là tổ hợp ngày + chiều (idempotent upsert, Req 19.6).
/// Không FK tới raw: aggregate tồn tại sau khi raw bị retention xóa. Cột là chiều nào có thể rỗng
/// thì dùng <see cref="Guid.Empty"/> (UUID zero) thay null để khóa chính không có null. <c>IsDemo</c> luôn nằm trong khóa.
/// </summary>
public static class AnalyticsAggregateKeys
{
    /// <summary>UUID zero: thay cho "không có showroom / không có CarModel" trong khóa chính.</summary>
    public static readonly Guid None = Guid.Empty;
}

public class DailyTraffic : Entity
{
    public DateOnly Day { get; set; }
    public bool IsDemo { get; set; }
    public int Visits { get; set; }
    public int UniqueVisitors { get; set; }
    public int PageViews { get; set; }

    public override object?[] GetKeys() => new object?[] { Day, IsDemo };
}

public class DailyCarViews : Entity
{
    public DateOnly Day { get; set; }
    public Guid CarModelId { get; set; }
    public bool IsDemo { get; set; }
    public int Views { get; set; }
    public int UniqueViewers { get; set; }

    public override object?[] GetKeys() => new object?[] { Day, CarModelId, IsDemo };
}

public class DailyLeads : Entity
{
    public DateOnly Day { get; set; }
    public string LeadType { get; set; } = string.Empty;
    public Guid ShowroomId { get; set; } = AnalyticsAggregateKeys.None;
    public Guid CarModelId { get; set; } = AnalyticsAggregateKeys.None;
    public bool IsDemo { get; set; }
    public int Count { get; set; }

    public override object?[] GetKeys() => new object?[] { Day, LeadType, ShowroomId, CarModelId, IsDemo };
}

public class DailyTestDrives : Entity
{
    public DateOnly Day { get; set; }
    public string Status { get; set; } = string.Empty;
    public Guid ShowroomId { get; set; } = AnalyticsAggregateKeys.None;
    public Guid CarModelId { get; set; } = AnalyticsAggregateKeys.None;
    public bool IsDemo { get; set; }
    public int Count { get; set; }

    public override object?[] GetKeys() => new object?[] { Day, Status, ShowroomId, CarModelId, IsDemo };
}

/// <summary>Số event bị loại theo ngày và lý do (Req 18.7, 18.8). PK <c>(day, reason)</c>.</summary>
public class DropCounter : Entity
{
    public DateOnly Day { get; set; }
    public string Reason { get; set; } = string.Empty;
    public long Count { get; set; }

    public override object?[] GetKeys() => new object?[] { Day, Reason };
}

/// <summary>Kết quả job aggregate theo ngày (<c>ana_aggregation_runs</c>, PK <c>day</c>).</summary>
public class AggregationRun : Entity
{
    public const string Succeeded = "Succeeded";
    public const string Failed = "Failed";

    public DateOnly Day { get; set; }
    public string Status { get; set; } = Succeeded;
    public DateTime ComputedAt { get; set; }
    public string? Error { get; set; }

    public override object?[] GetKeys() => new object?[] { Day };
}