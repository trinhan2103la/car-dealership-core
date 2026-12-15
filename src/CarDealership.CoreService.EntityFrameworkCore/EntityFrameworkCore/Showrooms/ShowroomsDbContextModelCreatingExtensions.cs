using System;
using CarDealership.CoreService.EntityFrameworkCore.Catalog;
using CarDealership.CoreService.Showrooms;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Volo.Abp;
using Volo.Abp.EntityFrameworkCore.Modeling;

namespace CarDealership.CoreService.EntityFrameworkCore.Showrooms;

/// <summary>
/// Cấu hình EF Core cho module Showrooms. Bảng tiền tố "shr_", tên bảng/cột snake_case ghi TƯỜNG MINH.
/// Index theo biểu thức (<c>lower(name)</c>) nằm trong migration (SQL thô) vì EF không mô tả được.
/// </summary>
public static class ShowroomsDbContextModelCreatingExtensions
{
    public const string TablePrefix = "shr_";

    public static void ConfigureShowrooms(this ModelBuilder builder)
    {
        Check.NotNull(builder, nameof(builder));

        builder.Entity<Showroom>(b =>
        {
            b.ToTable(TablePrefix + "showrooms", t =>
            {
                t.HasCheckConstraint("ck_shr_showrooms_name", "length(name) BETWEEN 1 AND 150");
                t.HasCheckConstraint("ck_shr_showrooms_address", "length(address) BETWEEN 1 AND 300");
                t.HasCheckConstraint("ck_shr_showrooms_province", "length(province) BETWEEN 1 AND 100");
                t.HasCheckConstraint("ck_shr_showrooms_phone", @"phone_normalized ~ '^\+84[0-9]{9}$'");
                t.HasCheckConstraint("ck_shr_showrooms_email", "email IS NULL OR length(email) <= 254");
                t.HasCheckConstraint("ck_shr_showrooms_status", "status IN ('Active', 'Inactive')");
                t.HasCheckConstraint(
                    "ck_shr_showrooms_opening_hours",
                    "jsonb_typeof(opening_hours) = 'array' AND jsonb_array_length(opening_hours) = 7");
                t.HasCheckConstraint(
                    "ck_shr_showrooms_coordinates",
                    "(latitude IS NULL) = (longitude IS NULL) AND (latitude IS NULL OR (latitude BETWEEN -90 AND 90 AND longitude BETWEEN -180 AND 180))");
            });
            b.ConfigureByConvention();
            b.ConfigureAuditedColumns();

            b.HasKey(x => x.Id);
            b.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
            b.Property(x => x.Name).HasColumnName("name").HasColumnType("text").IsRequired();
            b.Property(x => x.Address).HasColumnName("address").HasColumnType("text").IsRequired();
            b.Property(x => x.Province).HasColumnName("province").HasColumnType("text").IsRequired();
            b.Property(x => x.PhoneNormalized).HasColumnName("phone_normalized").HasColumnType("text").IsRequired();
            b.Property(x => x.Email).HasColumnName("email").HasColumnType("text");
            b.Property(x => x.Latitude).HasColumnName("latitude").HasColumnType("numeric(9,6)");
            b.Property(x => x.Longitude).HasColumnName("longitude").HasColumnType("numeric(9,6)");
            b.Property(x => x.Status).HasColumnName("status").HasColumnType("text").HasConversion<string>().IsRequired();
            b.Property(x => x.IsDemo).HasColumnName("is_demo").HasDefaultValue(false).IsRequired();

            // Giờ mở cửa: mảng 7 phần tử trong jsonb. OpeningHours là value object bất biến (thay nguyên khối khi sửa),
            // nhưng EF cần ValueComparer theo NỘI DUNG để biết khi nào "đã đổi": thiếu comparer thì sửa giờ không được lưu.
            b.Property(x => x.OpeningHours)
                .HasColumnName("opening_hours")
                .HasColumnType("jsonb")
                .IsRequired()
                .HasConversion(
                    v => OpeningHoursJson.Write(v),
                    v => OpeningHoursJson.Read(v),
                    new ValueComparer<OpeningHours>(
                        (a, c) => Equals(a, c),
                        a => a.GetHashCode(),
                        a => OpeningHoursJson.Read(OpeningHoursJson.Write(a))));

            // UNIQUE (lower(name)) là index biểu thức, tạo bằng SQL thô trong migration (ux_shr_showrooms_lower_name).
        });

        builder.Entity<UserShowroom>(b =>
        {
            b.ToTable(TablePrefix + "user_showrooms");
            b.ConfigureByConvention();

            b.HasKey(x => new { x.UserId, x.ShowroomId });
            b.Property(x => x.UserId).HasColumnName("user_id").ValueGeneratedNever();
            b.Property(x => x.ShowroomId).HasColumnName("showroom_id").ValueGeneratedNever();

            // user_id là AbpUsers.Id của module Identity: KHÔNG FK. showroom_id cùng module nên có FK, xóa Showroom thì xóa scope.
            b.HasOne<Showroom>().WithMany().HasForeignKey(x => x.ShowroomId).OnDelete(DeleteBehavior.Cascade);
            // Tra theo Showroom (ai phụ trách Showroom này); PK (user_id, showroom_id) đã phục vụ tra theo user.
            b.HasIndex(x => x.ShowroomId).HasDatabaseName("ix_shr_user_showrooms_showroom");
        });
    }
}

/// <summary>
/// Tên ràng buộc/index của Showrooms. Dùng cho mapping, migration SQL thô và ánh xạ vi phạm UNIQUE (SQLSTATE 23505)
/// sang lỗi 409 theo trường (<see cref="ShowroomUniqueViolations"/>).
/// </summary>
public static class ShowroomConstraints
{
    public const string ShowroomName = "ux_shr_showrooms_lower_name";
}