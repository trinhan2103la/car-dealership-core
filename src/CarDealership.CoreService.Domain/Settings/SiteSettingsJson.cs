using System.Text.Json;
using System.Text.Json.Serialization;

namespace CarDealership.CoreService.Settings;

/// <summary>
/// (De)serialize <see cref="SiteSettings"/> ↔ JSON của cột <c>values jsonb</c>. Đọc dùng
/// <see cref="JsonUnmappedMemberHandling.Disallow"/>: dữ liệu lưu có khóa ngoài schema là dữ liệu hỏng, phải lỗi to chứ
/// không im lặng bỏ qua (Req 16.2).
/// </summary>
public static class SiteSettingsJson
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };

    public static string Write(SiteSettings value) => JsonSerializer.Serialize(value, Options);

    public static SiteSettings Read(string json) =>
        JsonSerializer.Deserialize<SiteSettings>(json, Options) ?? SiteSettings.Empty;

    /// <summary>JSON công khai: chỉ khóa công khai, khóa null vắng mặt hoàn toàn.</summary>
    public static string WritePublic(PublicSiteSettings value) => JsonSerializer.Serialize(value, Options);
}