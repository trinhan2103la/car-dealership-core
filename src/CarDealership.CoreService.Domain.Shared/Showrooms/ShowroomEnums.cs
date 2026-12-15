using System.Text.Json.Serialization;

namespace CarDealership.CoreService.Showrooms;

/// <summary>Trạng thái Showroom (Req 11.1). Lưu dạng text trong cột <c>status</c>; JSON là chuỗi (<c>"Active"</c>).</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ShowroomStatus
{
    Active = 0,
    Inactive = 1,
}