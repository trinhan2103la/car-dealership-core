using System;
using System.Collections.Generic;
using System.Linq;
using Shouldly;
using Volo.Abp.Validation;
using Xunit;

namespace CarDealership.CoreService.Showrooms;

/// <summary>Task 4.4 (Req 11.1, 11.2, 11.4): invariant của aggregate Showroom, lỗi theo từng trường.</summary>
public class ShowroomTests
{
    internal static List<DayHoursInput> Hours() => new[] { "monday", "tuesday", "wednesday", "thursday", "friday", "saturday", "sunday" }
        .Select(d => new DayHoursInput(d, false, "08:00", "17:30")).ToList();

    internal static ShowroomInput Input(
        string? name = "Showroom Cầu Giấy", string? address = "123 Xuân Thủy, Cầu Giấy", string? province = "Hà Nội",
        string? phone = "0912 345 678", string? email = "caugiay@example.com",
        IReadOnlyList<DayHoursInput>? hours = null, decimal? lat = 21.036m, decimal? lng = 105.783m) =>
        new(name, address, province, phone, email, hours ?? Hours(), lat, lng);

    private static string[] Members(Action act) =>
        Should.Throw<AbpValidationException>(act).ValidationErrors.SelectMany(e => e.MemberNames).OrderBy(m => m, StringComparer.Ordinal).ToArray();

    [Fact]
    public void Valid_input_is_trimmed_and_normalized()
    {
        var showroom = new Showroom(Guid.NewGuid(), Input(name: "  Showroom Cầu Giấy  ", phone: "091.234.5678", email: "  a@b.vn "));

        showroom.Name.ShouldBe("Showroom Cầu Giấy");
        showroom.PhoneNormalized.ShouldBe("+84912345678");
        showroom.Email.ShouldBe("a@b.vn");
        showroom.Status.ShouldBe(ShowroomStatus.Active);
        showroom.IsDemo.ShouldBeFalse();
        showroom.OpeningHours.Days.Count.ShouldBe(7);
        showroom.Latitude.ShouldBe(21.036m);
    }

    [Fact]
    public void Email_and_coordinates_are_optional()
    {
        var showroom = new Showroom(Guid.NewGuid(), Input(email: "  ", lat: null, lng: null));

        showroom.Email.ShouldBeNull();
        showroom.Latitude.ShouldBeNull();
        showroom.Longitude.ShouldBeNull();
    }

    [Fact]
    public void Every_invalid_field_is_reported_in_one_exception()
    {
        var members = Members(() => new Showroom(Guid.NewGuid(), Input(
            name: "   ", address: "", province: " ", phone: "123", email: "not-an-email",
            hours: Hours().Where(h => h.Day != "monday").ToList(), lat: 100m, lng: 200m)));

        members.ShouldBe(new[]
        {
            "address", "email", "latitude", "longitude", "name", "openingHours.monday", "phone", "province",
        });
    }

    [Theory]
    [InlineData(150, true)]
    [InlineData(151, false)]
    public void Name_length_boundary(int length, bool ok)
    {
        var act = () => new Showroom(Guid.NewGuid(), Input(name: new string('a', length)));

        if (ok) { act().Name.Length.ShouldBe(length); } else { Members(() => act()).ShouldBe(new[] { "name" }); }
    }

    [Theory]
    [InlineData(300, true)]
    [InlineData(301, false)]
    public void Address_length_boundary(int length, bool ok)
    {
        var act = () => new Showroom(Guid.NewGuid(), Input(address: new string('a', length)));

        if (ok) { act().Address.Length.ShouldBe(length); } else { Members(() => act()).ShouldBe(new[] { "address" }); }
    }

    [Fact]
    public void Email_longer_than_254_is_rejected()
    {
        var email = new string('a', 60) + "@" + new string('b', 190) + ".com";

        Members(() => new Showroom(Guid.NewGuid(), Input(email: email))).ShouldBe(new[] { "email" });
    }

    [Fact]
    public void Latitude_without_longitude_is_rejected()
    {
        Members(() => new Showroom(Guid.NewGuid(), Input(lat: 10m, lng: null))).ShouldBe(new[] { "longitude" });
        Members(() => new Showroom(Guid.NewGuid(), Input(lat: null, lng: 10m))).ShouldBe(new[] { "latitude" });
    }

    [Fact]
    public void Coordinates_are_rounded_to_six_decimals()
    {
        var showroom = new Showroom(Guid.NewGuid(), Input(lat: 21.03612345m, lng: 105.78398765m));

        showroom.Latitude.ShouldBe(21.036123m);
        showroom.Longitude.ShouldBe(105.783988m);
    }

    [Fact]
    public void Update_replaces_every_field_but_keeps_status_and_identity()
    {
        var id = Guid.NewGuid();
        var showroom = new Showroom(id, Input(), ShowroomStatus.Inactive, isDemo: true);

        showroom.Update(Input(name: "Mới", phone: "84868123456"));

        showroom.Id.ShouldBe(id);
        showroom.Name.ShouldBe("Mới");
        showroom.PhoneNormalized.ShouldBe("+84868123456");
        showroom.Status.ShouldBe(ShowroomStatus.Inactive);
        showroom.IsDemo.ShouldBeTrue();
    }

    [Fact]
    public void Failed_update_leaves_showroom_unchanged()
    {
        var showroom = new Showroom(Guid.NewGuid(), Input());

        Should.Throw<AbpValidationException>(() => showroom.Update(Input(name: "", phone: "x")));

        showroom.Name.ShouldBe("Showroom Cầu Giấy");
        showroom.PhoneNormalized.ShouldBe("+84912345678");
    }
}