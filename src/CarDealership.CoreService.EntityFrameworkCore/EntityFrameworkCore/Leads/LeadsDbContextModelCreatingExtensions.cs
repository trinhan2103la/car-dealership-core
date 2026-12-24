using CarDealership.CoreService.EntityFrameworkCore.Catalog;
using CarDealership.CoreService.Leads;
using Microsoft.EntityFrameworkCore;
using Volo.Abp;
using Volo.Abp.EntityFrameworkCore.Modeling;

namespace CarDealership.CoreService.EntityFrameworkCore.Leads;

/// <summary>
/// Cấu hình EF Core cho module Leads. Bảng tiền tố "led_", tên bảng/cột snake_case ghi TƯỜNG MINH, enum lưu chuỗi có CHECK.
/// <c>car_model_id</c>, <c>showroom_id</c>, <c>actor_id</c> khác module nên không FK. Index duplicate là index MỘT PHẦN
/// (loại Spam) để truy vấn Possible_Duplicate không quét Lead rác (Req 5.10, 5.13).
/// </summary>
public static class LeadsDbContextModelCreatingExtensions
{
    public const string TablePrefix = "led_";

    public static void ConfigureLeads(this ModelBuilder builder)
    {
        Check.NotNull(builder, nameof(builder));

        builder.Entity<Lead>(b =>
        {
            b.ToTable(TablePrefix + "leads", t =>
            {
                t.HasCheckConstraint("ck_led_leads_type", "type IN ('Consultation', 'TestDrive', 'ShowroomContact')");
                t.HasCheckConstraint(
                    "ck_led_leads_status",
                    "status IN ('New', 'Contacted', 'Closed', 'Spam', 'Registered', 'Confirmed', 'Completed', 'Cancelled')");
                t.HasCheckConstraint("ck_led_leads_phone", @"phone_normalized ~ '^\+84[0-9]{9}$'");
                t.HasCheckConstraint("ck_led_leads_full_name", "length(full_name) BETWEEN 2 AND 100");
                t.HasCheckConstraint("ck_led_leads_email", "email IS NULL OR length(email) <= 254");
                t.HasCheckConstraint("ck_led_leads_message", "message IS NULL OR length(message) <= 1000");
                t.HasCheckConstraint("ck_led_leads_cancel_source", "cancel_source IS NULL OR cancel_source IN ('Customer', 'Showroom')");
                t.HasCheckConstraint(
                    "ck_led_leads_test_drive_status",
                    "(type = 'TestDrive') = (status IN ('Registered', 'Confirmed', 'Completed', 'Cancelled')) OR status = 'Spam' OR status = 'Closed'");
            });
            b.ConfigureByConvention();
            b.ConfigureAuditedColumns();
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
            b.Property(x => x.ReferenceCode).HasColumnName("reference_code").HasColumnType("text").IsRequired();
            b.Property(x => x.Type).HasColumnName("type").HasColumnType("text").HasConversion<string>().IsRequired();
            b.Property(x => x.Status).HasColumnName("status").HasColumnType("text").HasConversion<string>().IsRequired();
            b.Property(x => x.FullName).HasColumnName("full_name").HasColumnType("text").IsRequired();
            b.Property(x => x.PhoneNormalized).HasColumnName("phone_normalized").HasColumnType("text").IsRequired();
            b.Property(x => x.Email).HasColumnName("email").HasColumnType("text");
            b.Property(x => x.Message).HasColumnName("message").HasColumnType("text");
            b.Property(x => x.CarModelId).HasColumnName("car_model_id");
            b.Property(x => x.ShowroomId).HasColumnName("showroom_id");
            b.Property(x => x.ConsentAt).HasColumnName("consent_at").IsRequired();
            b.Property(x => x.ConsentVersion).HasColumnName("consent_version").HasColumnType("text").IsRequired();
            b.Property(x => x.DuplicateOfId).HasColumnName("duplicate_of_id");
            b.Property(x => x.IsPossibleDuplicate).HasColumnName("is_possible_duplicate").HasDefaultValue(false).IsRequired();
            b.Property(x => x.PreferredAt).HasColumnName("preferred_at");
            b.Property(x => x.ConfirmedSlotAt).HasColumnName("confirmed_slot_at");
            b.Property(x => x.RegisteredAt).HasColumnName("registered_at");
            b.Property(x => x.ConfirmedAt).HasColumnName("confirmed_at");
            b.Property(x => x.CompletedAt).HasColumnName("completed_at");
            b.Property(x => x.CancelledAt).HasColumnName("cancelled_at");
            b.Property(x => x.CancelSource).HasColumnName("cancel_source").HasColumnType("text").HasConversion<string>();
            b.Property(x => x.IsDemo).HasColumnName("is_demo").HasDefaultValue(false).IsRequired();

            b.HasIndex(x => x.ReferenceCode).IsUnique().HasDatabaseName("ux_led_leads_reference_code");
            b.HasIndex(x => new { x.PhoneNormalized, x.Type, x.CarModelId, x.CreationTime })
                .IsDescending(false, false, false, true)
                .HasFilter("status <> 'Spam'")
                .HasDatabaseName(LeadConstraints.DuplicateIndex);
            b.HasIndex(x => new { x.ShowroomId, x.CreationTime })
                .IsDescending(false, true)
                .HasDatabaseName("ix_led_leads_showroom");
            b.HasIndex(x => new { x.Type, x.Status }).HasDatabaseName("ix_led_leads_type_status");
            b.HasOne<Lead>().WithMany().HasForeignKey(x => x.DuplicateOfId).OnDelete(DeleteBehavior.SetNull);
        });

        builder.Entity<LeadHistory>(b =>
        {
            b.ToTable(TablePrefix + "lead_history", t =>
            {
                t.HasCheckConstraint("ck_led_lead_history_note", "note IS NULL OR length(note) <= 2000");
            });
            b.ConfigureByConvention();
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
            b.Property(x => x.LeadId).HasColumnName("lead_id").IsRequired();
            b.Property(x => x.ActorId).HasColumnName("actor_id");
            b.Property(x => x.FromStatus).HasColumnName("from_status").HasColumnType("text").HasConversion<string>();
            b.Property(x => x.ToStatus).HasColumnName("to_status").HasColumnType("text").HasConversion<string>();
            b.Property(x => x.Note).HasColumnName("note").HasColumnType("text");
            b.Property(x => x.CreatedAt).HasColumnName("created_at").IsRequired();
            b.HasIndex(x => new { x.LeadId, x.CreatedAt }).HasDatabaseName("ix_led_lead_history_lead");
            b.HasOne<Lead>().WithMany().HasForeignKey(x => x.LeadId).OnDelete(DeleteBehavior.Restrict);
        });
    }
}

public static class LeadConstraints
{
    public const string DuplicateIndex = "ix_led_leads_duplicate";
}