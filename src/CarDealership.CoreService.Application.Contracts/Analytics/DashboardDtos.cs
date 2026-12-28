using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Volo.Abp.Application.Services;

namespace CarDealership.CoreService.Analytics;

/// <summary>
/// Tham số <c>GET /api/analytics/dashboard</c>. Ngày là ngày lịch Asia/Ho_Chi_Minh, gồm cả hai biên, dạng <c>yyyy-MM-dd</c>.
/// Bỏ trống <see cref="From"/> và <see cref="To"/> thì dùng 30 ngày gần nhất đến hết hôm nay. Khoảng phải dài 1 đến 366 ngày.
/// </summary>
public class DashboardInput
{
    public DateOnly? From { get; set; }
    public DateOnly? To { get; set; }
    public DashboardGranularity Granularity { get; set; } = DashboardGranularity.Day;
    /// <summary>Chỉ lọc Lead và Test_Drive (traffic không có chiều Showroom). User có Showroom_Scope chỉ được chọn Showroom trong scope.</summary>
    public Guid? ShowroomId { get; set; }
    /// <summary>Lọc lượt xem xe, Lead và Test_Drive theo CarModel (traffic không có chiều này).</summary>
    public Guid? CarModelId { get; set; }
}

/// <summary>Conversion_Rate (Req 20.9). Mẫu số 0 thì <see cref="Value"/> null và <see cref="Label"/> là "Không xác định".</summary>
public class ConversionRateDto
{
    /// <summary>Phần trăm làm tròn 2 chữ số thập phân (half-away-from-zero); null khi không xác định.</summary>
    public decimal? Value { get; set; }
    public string? Label { get; set; }
}

/// <summary>
/// Unique_Visitor của một kỳ. <see cref="Available"/> = false khi kỳ chạm ngày đã bị xóa raw: <see cref="Value"/> null
/// (Req 19.9). Kỳ một ngày luôn khả dụng vì lấy từ Daily_Aggregate.
/// </summary>
public class UniqueVisitorsDto
{
    public long? Value { get; set; }
    public bool Available { get; set; }
}

public class LeadCountsDto
{
    public long Consultation { get; set; }
    public long TestDrive { get; set; }
    public long ShowroomContact { get; set; }
    public long Total { get; set; }
}

public class TestDriveCountsDto
{
    public long Registered { get; set; }
    public long Confirmed { get; set; }
    public long Completed { get; set; }
    public long Cancelled { get; set; }
}

/// <summary>Bộ số liệu của một kỳ (hoặc của cả khoảng).</summary>
public class DashboardMetricsDto
{
    public long Visits { get; set; }
    public UniqueVisitorsDto UniqueVisitors { get; set; } = new();
    public long PageViews { get; set; }
    public long CarDetailViews { get; set; }
    public LeadCountsDto Leads { get; set; } = new();
    public TestDriveCountsDto TestDrives { get; set; } = new();
}

public class DashboardBucketDto : DashboardMetricsDto
{
    /// <summary>Ngày đầu (gồm) của kỳ, đã cắt theo khoảng đã chọn.</summary>
    public DateOnly Start { get; set; }
    /// <summary>Ngày cuối (gồm) của kỳ, đã cắt theo khoảng đã chọn.</summary>
    public DateOnly End { get; set; }
}

public class TopCarModelDto
{
    public Guid CarModelId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Slug { get; set; } = string.Empty;
    public long Views { get; set; }
    /// <summary>Có Demo_Data trong số lượt xem của xe này (chỉ true ở môi trường demo).</summary>
    public bool ContainsDemoData { get; set; }
}

/// <summary>Chỉ số bán hàng (doanh thu, số xe bán, Sales_Order): chưa có Sales_Module nên không có giá trị số, kể cả 0 (Req 20.7).</summary>
public class UnsupportedMetricDto
{
    public bool NotSupported { get; set; } = true;
    public string Label { get; set; } = DashboardTexts.NotSupported;
}

public class SalesMetricsDto
{
    public UnsupportedMetricDto Revenue { get; set; } = new();
    public UnsupportedMetricDto VehiclesSold { get; set; } = new();
    public UnsupportedMetricDto SalesOrders { get; set; } = new();
}

/// <summary>Cờ "Dữ liệu demo" theo thẻ chỉ số (Req 20.8). Mọi cờ false ở môi trường không có Demo_Data.</summary>
public class DemoDataFlagsDto
{
    public bool Visits { get; set; }
    public bool UniqueVisitors { get; set; }
    public bool PageViews { get; set; }
    public bool CarDetailViews { get; set; }
    public bool TopCarModels { get; set; }
    public bool Leads { get; set; }
    public bool TestDrives { get; set; }
    public bool ConversionRate { get; set; }
}

public class DashboardDto
{
    public DateOnly From { get; set; }
    public DateOnly To { get; set; }
    public DashboardGranularity Granularity { get; set; }
    /// <summary>Số liệu của cả khoảng. Unique_Visitor ở đây cũng tính lại từ raw.</summary>
    public DashboardMetricsDto Totals { get; set; } = new();
    public ConversionRateDto ConversionRate { get; set; } = new();
    public List<DashboardBucketDto> Series { get; set; } = new();
    /// <summary>Tối đa 10 CarModel, bỏ xe có 0 lượt xem, sắp theo lượt xem giảm dần rồi slug tăng dần.</summary>
    public List<TopCarModelDto> TopCarModels { get; set; } = new();
    public SalesMetricsDto Sales { get; set; } = new();
    /// <summary>true nếu ít nhất một thẻ có Demo_Data.</summary>
    public bool ContainsDemoData { get; set; }
    public DemoDataFlagsDto DemoData { get; set; } = new();
    /// <summary>true: Lead, Test_Drive và tử số Conversion_Rate đã bị giới hạn theo Showroom_Scope của user.</summary>
    public bool ScopeRestricted { get; set; }
    /// <summary>Lần cập nhật gần nhất (UTC, cắt đến phút) của Daily_Aggregate trong khoảng; null nếu khoảng chưa có lần tính nào.</summary>
    public DateTime? LastUpdatedAt { get; set; }
}

public static class DashboardTexts
{
    public const string NotSupported = "Không hỗ trợ trong MVP";
}

/// <summary>Dashboard analytics (Req 20). Cần Permission <c>Analytics.View</c>.</summary>
public interface IAnalyticsDashboardAppService : IApplicationService
{
    Task<DashboardDto> GetAsync(DashboardInput input);
}
