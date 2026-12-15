using System;
using System.Collections.Generic;
using CarDealership.CoreService.Phones;
using CarDealership.CoreService.Text;
using Volo.Abp.Domain.Entities.Auditing;

namespace CarDealership.CoreService.Showrooms;

/// <summary>
/// Dữ liệu thô tạo/sửa Showroom. Mọi kiểm tra nằm ở <see cref="Showroom.Prepare"/> và trả lỗi THEO TỪNG TRƯỜNG.
/// </summary>
public sealed record ShowroomInput(
    string? Name,
    string? Address,
    string? Province,
    string? Phone,
    string? Email,
    IReadOnlyList<DayHoursInput>? OpeningHours,
    decimal? Latitude,
    decimal? Longitude);

/// <summary>Giá trị đã chuẩn hóa (trim, Normalized_Phone, <see cref="OpeningHours"/>) của một <see cref="ShowroomInput"/> hợp lệ.</summary>
public sealed record ShowroomValues(
    string Name,
    string Address,
    string Province,
    string PhoneNormalized,
    string? Email,
    OpeningHours OpeningHours,
    decimal? Latitude,
    decimal? Longitude);

/// <summary>
/// Aggregate root Showroom (bảng <c>shr_showrooms</c>, Req 11). Tên duy nhất không phân biệt hoa thường do UNIQUE
/// index <c>lower(name)</c> của DB quyết định (409 kể cả đồng thời); domain chỉ kiểm định dạng. Không soft delete:
/// <c>Inactive</c> là trạng thái nghiệp vụ. Đổi sang Inactive đi qua <see cref="ShowroomStatusManager"/>.
/// </summary>
public class Showroom : AuditedAggregateRoot<Guid>
{
    /// <summary>Tên đã trim, 1–150 ký tự.</summary>
    public string Name { get; private set; } = string.Empty;

    public string Address { get; private set; } = string.Empty;

    public string Province { get; private set; } = string.Empty;

    /// <summary>Normalized_Phone <c>+84</c> + 9 chữ số.</summary>
    public string PhoneNormalized { get; private set; } = string.Empty;

    public string? Email { get; private set; }

    public OpeningHours OpeningHours { get; private set; } = null!;

    public decimal? Latitude { get; private set; }

    public decimal? Longitude { get; private set; }

    public ShowroomStatus Status { get; private set; }

    public bool IsDemo { get; private set; }

    private Showroom()
    {
        // EF Core
    }

    public Showroom(Guid id, ShowroomInput input, ShowroomStatus status = ShowroomStatus.Active, bool isDemo = false)
        : base(id)
    {
        Apply(Prepare(input));
        Status = status;
        IsDemo = isDemo;
    }

    /// <summary>Sửa thông tin (không đổi trạng thái). Mọi trường lỗi được trả trong MỘT <c>AbpValidationException</c>.</summary>
    public void Update(ShowroomInput input) => Apply(Prepare(input));

    /// <summary>
    /// Đặt trạng thái. KHÔNG tự kiểm lịch lái thử tương lai (cần <c>IUpcomingTestDriveCounter</c>): luôn đi qua
    /// <see cref="ShowroomStatusManager"/> khi chuyển sang Inactive.
    /// </summary>
    public void SetStatus(ShowroomStatus status)
    {
        Status = status;
    }

    /// <summary>Validate + chuẩn hóa. Ném <c>AbpValidationException</c> (400) liệt kê đủ các trường lỗi.</summary>
    public static ShowroomValues Prepare(ShowroomInput input)
    {
        var errors = Validate(input, out var values);
        errors.ThrowIfAny();
        return values!;
    }

    /// <summary>Kiểm định dạng; trả lỗi theo trường (và giá trị đã chuẩn hóa khi không có lỗi) để người gọi gom hoặc ném.</summary>
    public static FieldErrors Validate(ShowroomInput input, out ShowroomValues? values)
    {
        var errors = new FieldErrors();

        var name = input.Name?.Trim() ?? string.Empty;
        if (name.Length == 0)
        {
            errors.Add("name", "Tên không được rỗng.");
        }
        else if (name.Length > ShowroomConsts.NameMaxLength)
        {
            errors.Add("name", $"Tên dài tối đa {ShowroomConsts.NameMaxLength} ký tự.");
        }

        var address = input.Address?.Trim() ?? string.Empty;
        if (address.Length == 0)
        {
            errors.Add("address", "Địa chỉ không được rỗng.");
        }
        else if (address.Length > ShowroomConsts.AddressMaxLength)
        {
            errors.Add("address", $"Địa chỉ dài tối đa {ShowroomConsts.AddressMaxLength} ký tự.");
        }

        var province = input.Province?.Trim() ?? string.Empty;
        if (province.Length == 0)
        {
            errors.Add("province", "Tỉnh/thành không được rỗng.");
        }
        else if (province.Length > ShowroomConsts.ProvinceMaxLength)
        {
            errors.Add("province", $"Tỉnh/thành dài tối đa {ShowroomConsts.ProvinceMaxLength} ký tự.");
        }

        if (!PhoneNumber.TryNormalize(input.Phone, out var phone))
        {
            errors.Add("phone", "Số điện thoại không hợp lệ (0/84/+84 và 9 chữ số).");
        }

        var email = string.IsNullOrWhiteSpace(input.Email) ? null : input.Email.Trim();
        if (email is not null && !EmailAddressRule.IsValid(email))
        {
            errors.Add("email", $"Email không đúng định dạng hoặc dài hơn {ShowroomConsts.EmailMaxLength} ký tự.");
        }

        var hours = OpeningHours.Create(input.OpeningHours);
        errors.AddRange(hours.Errors);

        var (lat, lng) = ValidateCoordinates(input.Latitude, input.Longitude, errors);

        values = errors.Any
            ? null
            : new ShowroomValues(name, address, province, phone, email, hours.Value!, lat, lng);
        return errors;
    }

    private static (decimal? Lat, decimal? Lng) ValidateCoordinates(decimal? lat, decimal? lng, FieldErrors errors)
    {
        if (lat is null != lng is null)
        {
            errors.Add(lat is null ? "latitude" : "longitude", "Vĩ độ và kinh độ phải cùng có hoặc cùng để trống.");
            return (null, null);
        }

        if (lat is null || lng is null)
        {
            return (null, null);
        }

        var ok = true;
        if (lat < ShowroomConsts.LatitudeMin || lat > ShowroomConsts.LatitudeMax)
        {
            errors.Add("latitude", $"Vĩ độ phải từ {ShowroomConsts.LatitudeMin} đến {ShowroomConsts.LatitudeMax}.");
            ok = false;
        }

        if (lng < ShowroomConsts.LongitudeMin || lng > ShowroomConsts.LongitudeMax)
        {
            errors.Add("longitude", $"Kinh độ phải từ {ShowroomConsts.LongitudeMin} đến {ShowroomConsts.LongitudeMax}.");
            ok = false;
        }

        return ok
            ? (Math.Round(lat.Value, ShowroomConsts.CoordinateScale), Math.Round(lng.Value, ShowroomConsts.CoordinateScale))
            : (null, null);
    }

    private void Apply(ShowroomValues values)
    {
        Name = values.Name;
        Address = values.Address;
        Province = values.Province;
        PhoneNormalized = values.PhoneNormalized;
        Email = values.Email;
        OpeningHours = values.OpeningHours;
        Latitude = values.Latitude;
        Longitude = values.Longitude;
    }
}