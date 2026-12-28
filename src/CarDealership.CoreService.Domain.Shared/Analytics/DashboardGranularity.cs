using System.Text.Json.Serialization;

namespace CarDealership.CoreService.Analytics;

/// <summary>Độ chi tiết của dashboard (Req 20.4): ngày, tuần (thứ Hai đến Chủ nhật) hoặc tháng theo lịch Asia/Ho_Chi_Minh.</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum DashboardGranularity
{
    Day,
    Week,
    Month,
}
