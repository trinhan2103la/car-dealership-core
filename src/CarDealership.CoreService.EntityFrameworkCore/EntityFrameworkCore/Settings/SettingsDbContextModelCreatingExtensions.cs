using CarDealership.CoreService.EntityFrameworkCore.Catalog;
using CarDealership.CoreService.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Volo.Abp;
using Volo.Abp.EntityFrameworkCore.Modeling;

namespace CarDealership.CoreService.EntityFrameworkCore.Settings;

/// <summary>
/// Cấu hình EF Core cho module Settings. Bảng tiền tố "set_", tên bảng/cột snake_case ghi TƯỜNG MINH.
/// <c>set_site_settings</c> chỉ có MỘT dòng (id cố định, CHECK chặn dòng thứ hai) chứa toàn bộ Website_Setting.
/// </summary>
public static class SettingsDbContextModelCreatingExtensions
{
    public const string TablePrefix = "set_";

    public static void ConfigureProjectSettings(this ModelBuilder builder)
    {
        Check.NotNull(builder, nameof(builder));

        builder.Entity<SiteSettingsDocument>(b =>
        {
            b.ToTable(TablePrefix + "site_settings", t =>
            {
                t.HasCheckConstraint("ck_set_site_settings_singleton", "id = '00000000-0000-0000-0000-0000000000a1'");
                t.HasCheckConstraint("ck_set_site_settings_values", "jsonb_typeof(\"values\") = 'object'");
            });
            b.ConfigureByConvention();
            b.ConfigureAuditedColumns();

            b.HasKey(x => x.Id);
            b.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();

            // SiteSettings là record bất biến (thay nguyên khối khi sửa); EF cần ValueComparer theo NỘI DUNG (JSON) để biết
            // khi nào "đã đổi": thiếu comparer thì sửa không được lưu.
            b.Property(x => x.Values)
                .HasColumnName("values")
                .HasColumnType("jsonb")
                .IsRequired()
                .HasConversion(
                    v => SiteSettingsJson.Write(v),
                    v => SiteSettingsJson.Read(v),
                    new ValueComparer<SiteSettings>(
                        (a, c) => SiteSettingsJson.Write(a!) == SiteSettingsJson.Write(c!),
                        a => SiteSettingsJson.Write(a).GetHashCode(),
                        a => SiteSettingsJson.Read(SiteSettingsJson.Write(a))));
        });
    }
}