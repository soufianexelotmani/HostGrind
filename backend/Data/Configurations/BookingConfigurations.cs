using HostGrid.Api.Entities.Booking;
using HostGrid.Api.Entities.Document;
using HostGrid.Api.Entities.Identity;
using HostGrid.Api.Entities.Organization;
using HostGrid.Api.Entities.Property;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HostGrid.Api.Data.Configurations;

internal sealed class GuestConfiguration : IEntityTypeConfiguration<Guest>
{
    public void Configure(EntityTypeBuilder<Guest> builder)
    {
        builder.ToTable("Guest", "booking");
        builder.HasKey(entity => entity.Id);
        builder.Property(entity => entity.Id).HasDefaultValueSql("NEWSEQUENTIALID()");
        builder.HasAlternateKey(entity => new { entity.OrganizationId, entity.Id });
        builder.Property(entity => entity.OrganizationId).IsConcurrencyToken();
        builder.HasOne<Organization>().WithMany()
            .HasForeignKey(entity => entity.OrganizationId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(entity => entity.RowVersion).IsRowVersion();
        builder.Property(entity => entity.Name).HasMaxLength(200);
        builder.Property(entity => entity.Phone).HasMaxLength(32);
        builder.Property(entity => entity.Email).HasMaxLength(254);
        builder.Property(entity => entity.EmailMatch).HasMaxLength(254);
        builder.Property(entity => entity.PhoneMatch).HasMaxLength(15);
        builder.HasIndex(entity => new { entity.OrganizationId, entity.EmailMatch }).HasFilter("[EmailMatch] IS NOT NULL");
        builder.HasIndex(entity => new { entity.OrganizationId, entity.PhoneMatch }).HasFilter("[PhoneMatch] IS NOT NULL");
    }
}

internal sealed class ReservationConfiguration : IEntityTypeConfiguration<Reservation>
{
    public void Configure(EntityTypeBuilder<Reservation> builder)
    {
        builder.ToTable("Reservation", "booking", table =>
        {
            table.HasCheckConstraint("CK_Reservation_Dates", "[CheckOutDate] > [CheckInDate]");
            table.HasCheckConstraint("CK_Reservation_Guests", "[Adults] > 0 AND [Children] >= 0");
            table.HasCheckConstraint("CK_Reservation_RevenueInput", "([RevenueInputMode] = 2 AND [GrossAmount] IS NULL AND [PlatformFees] IS NULL AND [PlatformFeeRate] IS NULL) OR ([RevenueInputMode] IN (0, 1) AND [GrossAmount] IS NOT NULL AND [PlatformFees] IS NOT NULL AND [GrossAmount] - [PlatformFees] = [NetPlatformRevenue] AND (([RevenueInputMode] = 0 AND [PlatformFeeRate] IS NULL) OR ([RevenueInputMode] = 1 AND [PlatformFeeRate] IS NOT NULL)))");
            table.HasCheckConstraint("CK_Reservation_ActualStay", "[ActualCheckOutAt] IS NULL OR ([ActualCheckInAt] IS NOT NULL AND [ActualCheckOutAt] >= [ActualCheckInAt])");
            table.HasCheckConstraint("CK_Reservation_AvailabilityRelease",
                "([AvailabilityReleasedFrom] IS NULL AND [AvailabilityReleasedAt] IS NULL AND [AvailabilityReleasedBy] IS NULL) OR " +
                "([AvailabilityReleasedFrom] IS NOT NULL AND [AvailabilityReleasedAt] IS NOT NULL AND [AvailabilityReleasedBy] IS NOT NULL " +
                "AND [AvailabilityReleasedFrom] >= [CheckInDate] AND [AvailabilityReleasedFrom] < [CheckOutDate] " +
                "AND ([Status] = 5 AND [ActualCheckInAt] IS NULL OR [Status] = 3 AND [ActualCheckOutAt] IS NOT NULL " +
                "OR [Status] = 4 AND [ActualCheckInAt] IS NULL))");
            table.HasCheckConstraint("CK_Reservation_Source", "[Source] BETWEEN 0 AND 2");
            table.HasCheckConstraint("CK_Reservation_GrossAmount", "[GrossAmount] >= 0");
            table.HasCheckConstraint("CK_Reservation_PlatformFees", "[PlatformFees] >= 0");
            table.HasCheckConstraint("CK_Reservation_PlatformFeeRate", "[PlatformFeeRate] BETWEEN 0 AND 100");
            table.HasCheckConstraint("CK_Reservation_RevenueInputMode", "[RevenueInputMode] BETWEEN 0 AND 2");
            table.HasCheckConstraint("CK_Reservation_NetPlatformRevenue", "[NetPlatformRevenue] >= 0");
            table.HasCheckConstraint("CK_Reservation_CommissionRateSnapshot", "[CommissionRateSnapshot] BETWEEN 0 AND 100");
            table.HasCheckConstraint("CK_Reservation_CommissionAmount", "[CommissionAmount] >= 0");
            table.HasCheckConstraint("CK_Reservation_Status", "[Status] BETWEEN 0 AND 5");
            table.HasCheckConstraint("CK_Reservation_PaymentStatus", "[PaymentStatus] BETWEEN 0 AND 4");
        });
        builder.HasKey(entity => entity.Id);
        builder.Property(entity => entity.Id).HasDefaultValueSql("NEWSEQUENTIALID()");
        builder.HasAlternateKey(entity => new { entity.OrganizationId, entity.Id });
        builder.Property(entity => entity.OrganizationId).IsConcurrencyToken();
        builder.HasOne<Organization>().WithMany()
            .HasForeignKey(entity => entity.OrganizationId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(entity => entity.RowVersion).IsRowVersion();
        builder.Property(entity => entity.Reference).HasMaxLength(40);
        builder.Property(entity => entity.ExternalBookingId).HasMaxLength(200).UseCollation("Latin1_General_100_BIN2");
        builder.Property(entity => entity.GrossAmount).HasPrecision(18, 2);
        builder.Property(entity => entity.PlatformFees).HasPrecision(18, 2);
        builder.Property(entity => entity.PlatformFeeRate).HasPrecision(5, 2);
        builder.Property(entity => entity.NetPlatformRevenue).HasPrecision(18, 2);
        builder.Property(entity => entity.CommissionRateSnapshot).HasPrecision(5, 2);
        builder.Property(entity => entity.CommissionAmount).HasPrecision(18, 2);
        builder.Property(entity => entity.ActualCheckInAt).HasColumnType("datetime2");
        builder.Property(entity => entity.ActualCheckOutAt).HasColumnType("datetime2");
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(entity => entity.AvailabilityReleasedBy)
            .OnDelete(DeleteBehavior.Restrict);
        builder.Property(entity => entity.Notes).HasMaxLength(4000);
        builder.Property(entity => entity.HistoricalReason).HasMaxLength(1000);
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(entity => entity.ConfirmedBy).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(entity => entity.HistoricalEnteredBy).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<StoredFile>().WithMany().HasForeignKey(row => new { row.OrganizationId, row.HistoricalEvidenceId })
            .HasPrincipalKey(row => new { row.OrganizationId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Property>().WithMany()
            .HasForeignKey(entity => new { entity.OrganizationId, entity.PropertyId })
            .HasPrincipalKey(entity => new { entity.OrganizationId, entity.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Guest>().WithMany()
            .HasForeignKey(entity => new { entity.OrganizationId, entity.GuestId })
            .HasPrincipalKey(entity => new { entity.OrganizationId, entity.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(entity => new { entity.OrganizationId, entity.Reference }).IsUnique();
        builder.HasIndex(entity => new { entity.OrganizationId, entity.Source, entity.ExternalBookingId })
            .IsUnique().HasFilter("[ExternalBookingId] IS NOT NULL")
            .HasDatabaseName("UX_Reservation_Organization_Source_ExternalBookingId");
        builder.HasIndex(entity => new { entity.OrganizationId, entity.PropertyId, entity.CheckInDate, entity.CheckOutDate });
        builder.Property(entity => entity.AvailabilityReleaseReason).HasMaxLength(1000);
    }
}

internal sealed class ReservationPriceRevisionConfiguration : IEntityTypeConfiguration<ReservationPriceRevision>
{
    public void Configure(EntityTypeBuilder<ReservationPriceRevision> builder)
    {
        builder.ToTable("ReservationPriceRevision", "booking");
        builder.HasKey(row => row.Id);
        builder.Property(row => row.Id).HasDefaultValueSql("NEWSEQUENTIALID()");
        builder.HasAlternateKey(row => new { row.OrganizationId, row.Id });
        builder.HasIndex(row => new { row.OrganizationId, row.ReservationId, row.Number }).IsUnique();
        builder.Property(row => row.GrossAmount).HasPrecision(18, 2);
        builder.Property(row => row.PlatformFees).HasPrecision(18, 2);
        builder.Property(row => row.NetAmount).HasPrecision(18, 2);
        builder.HasOne<Reservation>().WithMany().HasForeignKey(row => new { row.OrganizationId, row.ReservationId })
            .HasPrincipalKey(row => new { row.OrganizationId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(row => row.ActorId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(row => row.Nights).WithOne().HasForeignKey(row => new { row.OrganizationId, row.RevisionId })
            .HasPrincipalKey(row => new { row.OrganizationId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ReservationNightPriceConfiguration : IEntityTypeConfiguration<ReservationNightPrice>
{
    public void Configure(EntityTypeBuilder<ReservationNightPrice> builder)
    {
        builder.ToTable("ReservationNightPrice", "booking", table =>
            table.HasCheckConstraint("CK_ReservationNightPrice_Amount", "[Amount] >= 0"));
        builder.HasKey(row => row.Id);
        builder.Property(row => row.Id).HasDefaultValueSql("NEWSEQUENTIALID()");
        builder.HasIndex(row => new { row.OrganizationId, row.RevisionId, row.Night }).IsUnique();
        builder.Property(row => row.Amount).HasPrecision(18, 2);
        builder.Property(row => row.Source).HasMaxLength(16);
    }
}

internal sealed class ReservationPaymentConfiguration : IEntityTypeConfiguration<ReservationPayment>
{
    public void Configure(EntityTypeBuilder<ReservationPayment> builder)
    {
        builder.ToTable("ReservationPayment", "booking", table =>
        {
            table.HasCheckConstraint("CK_ReservationPayment_Amount", "[Amount] > 0");
            table.HasCheckConstraint("CK_ReservationPayment_Receiver", "[Receiver] BETWEEN 0 AND 4");
            table.HasCheckConstraint("CK_ReservationPayment_Method", "[Method] BETWEEN 0 AND 4");
        });
        builder.HasKey(entity => entity.Id);
        builder.Property(entity => entity.Id).HasDefaultValueSql("NEWSEQUENTIALID()");
        builder.HasAlternateKey(entity => new { entity.OrganizationId, entity.Id });
        builder.Property(entity => entity.OrganizationId).IsConcurrencyToken();
        builder.HasOne<Organization>().WithMany()
            .HasForeignKey(entity => entity.OrganizationId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(entity => entity.Amount).HasPrecision(18, 2);
        builder.Property(entity => entity.Currency).HasMaxLength(3).IsRequired();
        builder.Property(entity => entity.Reference).HasMaxLength(100);
        builder.Property(entity => entity.Notes).HasMaxLength(1000);
        builder.Property(entity => entity.RecordedAt).HasColumnType("datetime2");
        builder.Property(entity => entity.RowVersion).IsRowVersion();
        builder.HasIndex(entity => new { entity.OrganizationId, entity.ReservationId, entity.IdempotencyKey }).IsUnique().HasFilter("[IdempotencyKey] IS NOT NULL");
        builder.HasOne<Reservation>().WithMany()
            .HasForeignKey(entity => new { entity.OrganizationId, entity.ReservationId })
            .HasPrincipalKey(entity => new { entity.OrganizationId, entity.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ReservationCancellationConfiguration : IEntityTypeConfiguration<ReservationCancellation>
{
    public void Configure(EntityTypeBuilder<ReservationCancellation> builder)
    {
        builder.ToTable("ReservationCancellation", "booking", table =>
        {
            table.HasCheckConstraint("CK_ReservationCancellation_RetainedFee", "[RetainedFee] >= 0");
        });
        builder.HasKey(entity => entity.Id);
        builder.Property(entity => entity.Id).HasDefaultValueSql("NEWSEQUENTIALID()");
        builder.HasAlternateKey(entity => new { entity.OrganizationId, entity.Id });
        builder.Property(entity => entity.OrganizationId).IsConcurrencyToken();
        builder.HasOne<Organization>().WithMany()
            .HasForeignKey(entity => entity.OrganizationId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(entity => entity.Reason).HasMaxLength(1000);
        builder.Property(entity => entity.CancelledAt).HasColumnType("datetime2");
        builder.Property(entity => entity.RetainedFee).HasPrecision(18, 2);
        builder.Property(entity => entity.ActualPlatformFees).HasPrecision(18, 2);
        builder.Property(entity => entity.NetCancellationRevenue).HasPrecision(18, 2);
        builder.Property(entity => entity.CancellationCommission).HasPrecision(18, 2);
        builder.Property(entity => entity.OutstandingBalance).HasPrecision(18, 2);
        builder.Property(entity => entity.RefundPayable).HasPrecision(18, 2);
        builder.Property(entity => entity.CancelledAt).HasColumnType("datetime2");
        builder.Property(entity => entity.RecordedAt).HasColumnType("datetime2");
        builder.Property(entity => entity.RowVersion).IsRowVersion();
        builder.HasOne<Reservation>().WithMany()
            .HasForeignKey(entity => new { entity.OrganizationId, entity.ReservationId })
            .HasPrincipalKey(entity => new { entity.OrganizationId, entity.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(entity => new { entity.OrganizationId, entity.ReservationId }).IsUnique();
    }
}

internal sealed class ReservationRefundConfiguration : IEntityTypeConfiguration<ReservationRefund>
{
    public void Configure(EntityTypeBuilder<ReservationRefund> builder)
    {
        builder.ToTable("ReservationRefund", "booking", table =>
        {
            table.HasCheckConstraint("CK_ReservationRefund_Amount", "[Amount] > 0");
            table.HasCheckConstraint("CK_ReservationRefund_Payer", "[Payer] BETWEEN 0 AND 4");
        });
        builder.HasKey(entity => entity.Id);
        builder.Property(entity => entity.Id).HasDefaultValueSql("NEWSEQUENTIALID()");
        builder.HasAlternateKey(entity => new { entity.OrganizationId, entity.Id });
        builder.Property(entity => entity.OrganizationId).IsConcurrencyToken();
        builder.HasOne<Organization>().WithMany()
            .HasForeignKey(entity => entity.OrganizationId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(entity => entity.Amount).HasPrecision(18, 2);
        builder.Property(entity => entity.Currency).HasMaxLength(3).IsRequired();
        builder.Property(entity => entity.Reference).HasMaxLength(100);
        builder.Property(entity => entity.Reason).HasMaxLength(1000);
        builder.Property(entity => entity.RefundedOn).HasColumnType("date");
        builder.Property(entity => entity.RecordedAt).HasColumnType("datetime2");
        builder.Property(entity => entity.RowVersion).IsRowVersion();
        builder.HasIndex(entity => new { entity.OrganizationId, entity.ReservationId, entity.IdempotencyKey }).IsUnique().HasFilter("[IdempotencyKey] IS NOT NULL");
        builder.HasOne<Reservation>().WithMany()
            .HasForeignKey(entity => new { entity.OrganizationId, entity.ReservationId })
            .HasPrincipalKey(entity => new { entity.OrganizationId, entity.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ReservationPayment>().WithMany()
            .HasForeignKey(entity => new { entity.OrganizationId, entity.PaymentId, entity.ReservationId })
            .HasPrincipalKey(entity => new { entity.OrganizationId, entity.Id, entity.ReservationId }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ReservationStatusHistoryConfiguration : IEntityTypeConfiguration<ReservationStatusHistory>
{
    public void Configure(EntityTypeBuilder<ReservationStatusHistory> builder)
    {
        builder.ToTable("ReservationStatusHistory", "booking", table =>
        {
            table.HasCheckConstraint("CK_ReservationStatusHistory_OldStatus", "[OldStatus] BETWEEN 0 AND 5");
            table.HasCheckConstraint("CK_ReservationStatusHistory_NewStatus", "[NewStatus] BETWEEN 0 AND 5");
        });
        builder.HasKey(entity => entity.Id);
        builder.Property(entity => entity.Id).HasDefaultValueSql("NEWSEQUENTIALID()");
        builder.HasAlternateKey(entity => new { entity.OrganizationId, entity.Id });
        builder.Property(entity => entity.OrganizationId).IsConcurrencyToken();
        builder.HasOne<Organization>().WithMany()
            .HasForeignKey(entity => entity.OrganizationId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(entity => entity.ChangedAt).HasColumnType("datetime2");
        builder.Property(entity => entity.ActionCode).HasMaxLength(40);
        builder.Property(entity => entity.EffectiveAt).HasColumnType("datetime2");
        builder.Property(entity => entity.Reason).HasMaxLength(1000);
        builder.Property(entity => entity.AcknowledgedWarnings).HasMaxLength(250);
        builder.Property(entity => entity.TimestampReason).HasMaxLength(1000);
        builder.HasIndex(entity => new { entity.OrganizationId, entity.ReservationId, entity.ChangedAt });
        builder.HasOne<Reservation>().WithMany()
            .HasForeignKey(entity => new { entity.OrganizationId, entity.ReservationId })
            .HasPrincipalKey(entity => new { entity.OrganizationId, entity.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ApplicationUser>().WithMany()
            .HasForeignKey(entity => entity.ActorId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class CalendarBlockConfiguration : IEntityTypeConfiguration<CalendarBlock>
{
    public void Configure(EntityTypeBuilder<CalendarBlock> builder)
    {
        builder.ToTable("CalendarBlock", "booking", table =>
        {
            table.HasCheckConstraint("CK_CalendarBlock_Dates", "[EndDate] > [StartDate]");
            table.HasCheckConstraint("CK_CalendarBlock_Status", "[Status] BETWEEN 0 AND 1");
            table.HasCheckConstraint("CK_CalendarBlock_Category", "[Category] BETWEEN 0 AND 4");
            table.HasCheckConstraint("CK_CalendarBlock_Release", "[AvailabilityReleasedFrom] IS NULL OR " +
                "([Status] = 1 AND [AvailabilityReleasedFrom] >= [StartDate] AND [AvailabilityReleasedFrom] < [EndDate])");
        });
        builder.HasKey(entity => entity.Id);
        builder.Property(entity => entity.Id).HasDefaultValueSql("NEWSEQUENTIALID()");
        builder.HasAlternateKey(entity => new { entity.OrganizationId, entity.Id });
        builder.Property(entity => entity.OrganizationId).IsConcurrencyToken();
        builder.HasOne<Organization>().WithMany()
            .HasForeignKey(entity => entity.OrganizationId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(entity => entity.RowVersion).IsRowVersion();
        builder.Property(entity => entity.Reason).HasMaxLength(500);
        builder.Property(entity => entity.Description).HasMaxLength(500);
        builder.Property(entity => entity.CancellationReason).HasMaxLength(500);
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(entity => entity.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(entity => entity.UpdatedByUserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(entity => entity.CancelledByUserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Property>().WithMany()
            .HasForeignKey(entity => new { entity.OrganizationId, entity.PropertyId })
            .HasPrincipalKey(entity => new { entity.OrganizationId, entity.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(entity => new { entity.OrganizationId, entity.PropertyId, entity.StartDate, entity.EndDate });
    }
}

internal sealed class ReservationNightConfiguration : IEntityTypeConfiguration<ReservationNight>
{
    public void Configure(EntityTypeBuilder<ReservationNight> builder)
    {
        builder.ToTable("ReservationNight", "booking", table =>
        {
            table.HasCheckConstraint("CK_ReservationNight_NetAmount", "[NetAmount] >= 0");
            table.HasCheckConstraint("CK_ReservationNight_CommissionAmount", "[CommissionAmount] >= 0");
            table.HasCheckConstraint("CK_ReservationNight_CommissionRateSnapshot", "[CommissionRateSnapshot] BETWEEN 0 AND 100");
        });
        builder.HasKey(entity => entity.Id);
        builder.Property(entity => entity.Id).HasDefaultValueSql("NEWSEQUENTIALID()");
        builder.HasAlternateKey(entity => new { entity.OrganizationId, entity.Id });
        builder.Property(entity => entity.OrganizationId).IsConcurrencyToken();
        builder.HasOne<Organization>().WithMany()
            .HasForeignKey(entity => entity.OrganizationId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(entity => entity.NetAmount).HasPrecision(18, 2);
        builder.Property(entity => entity.CommissionAmount).HasPrecision(18, 2);
        builder.Property(entity => entity.CommissionRateSnapshot).HasPrecision(5, 2);
        builder.HasOne<Reservation>().WithMany()
            .HasForeignKey(entity => new { entity.OrganizationId, entity.ReservationId, entity.PropertyId })
            .HasPrincipalKey(entity => new { entity.OrganizationId, entity.Id, entity.PropertyId }).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(entity => new { entity.OrganizationId, entity.ReservationId, entity.NightDate }).IsUnique();
        builder.HasIndex(entity => new { entity.OrganizationId, entity.PropertyId, entity.NightDate });
    }
}
