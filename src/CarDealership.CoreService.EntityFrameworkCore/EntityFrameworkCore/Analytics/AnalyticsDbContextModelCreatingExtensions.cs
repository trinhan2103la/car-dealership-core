using CarDealership.CoreService.Analytics;
using Microsoft.EntityFrameworkCore;
using Volo.Abp;

namespace CarDealership.CoreService.EntityFrameworkCore.Analytics;

/// <summary>
/// Cấu hình EF Core cho module Analytics. Bảng tiền tố "ana_", tên bảng/cột snake_case ghi TƯỜNG MINH.
/// Không có FK nào (raw và aggregate độc lập; aggregate sống sau retention) và không có cột IP/User-Agent/PII (Req 18.6).
/// Khóa aggregate là tổ hợp ngày + chiều, chiều rỗng dùng UUID zero.
/// </summary>
public static class AnalyticsDbContextModelCreatingExtensions
{
    public const string TablePrefix = "ana_";

    public static void ConfigureAnalytics(this ModelBuilder builder)
    {
        Check.NotNull(builder, nameof(builder));

        builder.Entity<AnalyticsEvent>(b =>
        {
            b.ToTable(TablePrefix + "events", t =>
            {
                t.HasCheckConstraint("ck_ana_events_type", "type IN ('page_view', 'car_detail_view')");
                t.HasCheckConstraint("ck_ana_events_device", "device IN ('mobile', 'tablet', 'desktop')");
            });
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).HasColumnName("id").ValueGeneratedOnAdd().UseIdentityAlwaysColumn();
            b.Property(x => x.Type).HasColumnName("type").HasColumnType("text").IsRequired();
            b.Property(x => x.VisitorId).HasColumnName("visitor_id").IsRequired();
            b.Property(x => x.Path).HasColumnName("path").HasColumnType("text").HasMaxLength(AnalyticsEvent.MaxPathLength).IsRequired();
            b.Property(x => x.CarModelId).HasColumnName("car_model_id");
            b.Property(x => x.ReferrerDomain).HasColumnName("referrer_domain").HasColumnType("text")
                .HasMaxLength(AnalyticsEvent.MaxReferrerDomainLength).IsRequired();
            b.Property(x => x.Device).HasColumnName("device").HasColumnType("text").IsRequired();
            // Template bật Npgsql.EnableLegacyTimestampBehavior: ép UTC khi đọc, giống aud_entries.
            b.Property(x => x.ClientAt).HasColumnName("client_at").HasColumnType("timestamp with time zone").IsRequired()
                .HasConversion(v => v, v => v.ToUniversalTime());
            b.Property(x => x.ReceivedAt).HasColumnName("received_at").HasColumnType("timestamp with time zone").IsRequired()
                .HasConversion(v => v, v => v.ToUniversalTime());
            b.Property(x => x.IsDemo).HasColumnName("is_demo").HasDefaultValue(false).IsRequired();

            // Retention và job aggregate quét theo thời điểm nhận.
            b.HasIndex(x => x.ReceivedAt).HasDatabaseName("ix_ana_events_received_at");
            // Sắp theo (visitor, client_at) để tính Visit và khử trùng lặp.
            b.HasIndex(x => new { x.VisitorId, x.ClientAt }).HasDatabaseName("ix_ana_events_visitor_client_at");
        });

        builder.Entity<DailyTraffic>(b =>
        {
            b.ToTable(TablePrefix + "daily_traffic");
            b.HasKey(x => new { x.Day, x.IsDemo });
            b.Property(x => x.Day).HasColumnName("day").HasColumnType("date");
            b.Property(x => x.IsDemo).HasColumnName("is_demo");
            b.Property(x => x.Visits).HasColumnName("visits").IsRequired();
            b.Property(x => x.UniqueVisitors).HasColumnName("unique_visitors").IsRequired();
            b.Property(x => x.PageViews).HasColumnName("page_views").IsRequired();
        });

        builder.Entity<DailyCarViews>(b =>
        {
            b.ToTable(TablePrefix + "daily_car_views");
            b.HasKey(x => new { x.Day, x.CarModelId, x.IsDemo });
            b.Property(x => x.Day).HasColumnName("day").HasColumnType("date");
            b.Property(x => x.CarModelId).HasColumnName("car_model_id");
            b.Property(x => x.IsDemo).HasColumnName("is_demo");
            b.Property(x => x.Views).HasColumnName("views").IsRequired();
            b.Property(x => x.UniqueViewers).HasColumnName("unique_viewers").IsRequired();
        });

        builder.Entity<DailyLeads>(b =>
        {
            b.ToTable(TablePrefix + "daily_leads", t =>
                t.HasCheckConstraint("ck_ana_daily_leads_type", "lead_type IN ('Consultation', 'TestDrive', 'ShowroomContact')"));
            b.HasKey(x => new { x.Day, x.LeadType, x.ShowroomId, x.CarModelId, x.IsDemo });
            b.Property(x => x.Day).HasColumnName("day").HasColumnType("date");
            b.Property(x => x.LeadType).HasColumnName("lead_type").HasColumnType("text");
            b.Property(x => x.ShowroomId).HasColumnName("showroom_id");
            b.Property(x => x.CarModelId).HasColumnName("car_model_id");
            b.Property(x => x.IsDemo).HasColumnName("is_demo");
            b.Property(x => x.Count).HasColumnName("count").IsRequired();
        });

        builder.Entity<DailyTestDrives>(b =>
        {
            b.ToTable(TablePrefix + "daily_test_drives", t =>
                t.HasCheckConstraint("ck_ana_daily_test_drives_status", "status IN ('Registered', 'Confirmed', 'Completed', 'Cancelled')"));
            b.HasKey(x => new { x.Day, x.Status, x.ShowroomId, x.CarModelId, x.IsDemo });
            b.Property(x => x.Day).HasColumnName("day").HasColumnType("date");
            b.Property(x => x.Status).HasColumnName("status").HasColumnType("text");
            b.Property(x => x.ShowroomId).HasColumnName("showroom_id");
            b.Property(x => x.CarModelId).HasColumnName("car_model_id");
            b.Property(x => x.IsDemo).HasColumnName("is_demo");
            b.Property(x => x.Count).HasColumnName("count").IsRequired();
        });

        builder.Entity<DropCounter>(b =>
        {
            b.ToTable(TablePrefix + "drop_counters");
            b.HasKey(x => new { x.Day, x.Reason });
            b.Property(x => x.Day).HasColumnName("day").HasColumnType("date");
            b.Property(x => x.Reason).HasColumnName("reason").HasColumnType("text");
            b.Property(x => x.Count).HasColumnName("count").IsRequired();
        });

        builder.Entity<AggregationRun>(b =>
        {
            b.ToTable(TablePrefix + "aggregation_runs", t =>
                t.HasCheckConstraint("ck_ana_aggregation_runs_status", "status IN ('Succeeded', 'Failed')"));
            b.HasKey(x => x.Day);
            b.Property(x => x.Day).HasColumnName("day").HasColumnType("date");
            b.Property(x => x.Status).HasColumnName("status").HasColumnType("text").IsRequired();
            b.Property(x => x.ComputedAt).HasColumnName("computed_at").HasColumnType("timestamp with time zone").IsRequired()
                .HasConversion(v => v, v => v.ToUniversalTime());
            b.Property(x => x.Error).HasColumnName("error").HasColumnType("text");
        });
    }
}