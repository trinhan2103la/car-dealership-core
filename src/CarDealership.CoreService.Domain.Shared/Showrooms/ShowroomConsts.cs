namespace CarDealership.CoreService.Showrooms;

/// <summary>Giới hạn của module Showrooms (Req 11). Một nguồn duy nhất cho validation, mapping và test.</summary>
public static class ShowroomConsts
{
    public const int NameMaxLength = 150;
    public const int AddressMaxLength = 300;
    public const int ProvinceMaxLength = 100;
    public const int EmailMaxLength = 254;

    public const decimal LatitudeMin = -90m;
    public const decimal LatitudeMax = 90m;
    public const decimal LongitudeMin = -180m;
    public const decimal LongitudeMax = 180m;

    /// <summary>Số chữ số thập phân lưu của lat/lng (cột <c>numeric(9,6)</c>).</summary>
    public const int CoordinateScale = 6;

    /// <summary>Loại thực thể ghi trong <c>aud_entries.entity_type</c> (Req 17.1).</summary>
    public const string EntityType = "Showroom";

    /// <summary>Gán Showroom_Scope được ghi audit trên thực thể Admin_User (Req 17.1: Role assignment/Admin_User).</summary>
    public const string ScopeAuditEntityType = "AdminUser";

    /// <summary>Số Showroom tối đa trong một Showroom_Scope (chặn payload bất thường).</summary>
    public const int ScopeMaxCount = 200;
}