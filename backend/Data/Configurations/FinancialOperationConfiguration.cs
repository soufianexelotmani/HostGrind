using HostGrid.Api.Entities.Booking;
using HostGrid.Api.Entities.Finance;
using HostGrid.Api.Entities.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HostGrid.Api.Data.Configurations;

internal sealed class FinancialOperationConfiguration : IEntityTypeConfiguration<FinancialOperation>
{
    internal const string ActiveIndex = "UX_FinancialOperation_PreparedReservation";
    internal const string ClientIdentityIndex = "UX_FinancialOperation_ClientIdentity";

    public void Configure(EntityTypeBuilder<FinancialOperation> builder)
    {
        builder.ToTable("FinancialOperation", "finance", table =>
        {
            table.HasCheckConstraint("CK_FinancialOperation_Identity", """
                [Id] <> '00000000-0000-0000-0000-000000000000' AND
                [ClientRequestId] <> '00000000-0000-0000-0000-000000000000' AND
                [OrganizationId] <> '00000000-0000-0000-0000-000000000000' AND
                [ReservationId] <> '00000000-0000-0000-0000-000000000000' AND
                [InitiatedBy] <> '00000000-0000-0000-0000-000000000000' AND [FingerprintVersion] > 0
                """);
            table.HasCheckConstraint("CK_FinancialOperation_KindState",
                "[Kind] BETWEEN 1 AND 5 AND [State] BETWEEN 1 AND 4");
            table.HasCheckConstraint("CK_FinancialOperation_CancellationBasis",
                "([Kind] = 3 AND [CancellationBasis] IS NOT NULL) OR ([Kind] <> 3 AND [CancellationBasis] IS NULL)");
            table.HasCheckConstraint("CK_FinancialOperation_StateShape", """
                ([State] = 1 AND [PreparedIntent] IS NOT NULL AND ISJSON([PreparedIntent]) = 1
                    AND DATALENGTH([PreparedIntent]) <= 16384
                    AND [CompletedAt] IS NULL AND [ResolvedBy] IS NULL AND [ResultCode] IS NULL)
                OR
                ([State] <> 1 AND [PreparedIntent] IS NULL
                    AND [CompletedAt] IS NOT NULL AND [CompletedAt] >= [CreatedAt]
                    AND [ResolvedBy] IS NOT NULL AND [ResultCode] IS NOT NULL
                    AND [ResolvedBy] <> '00000000-0000-0000-0000-000000000000'
                    AND DATALENGTH([ResultCode]) > 0
                    AND [ResultCode] COLLATE Latin1_General_100_BIN2 NOT LIKE '%[^a-z0-9_]%'
                    AND DATALENGTH([ResultCode]) = LEN([ResultCode])
                    AND ([State] = 4 OR [ResolvedBy] = [InitiatedBy]))
                """);
            table.HasCheckConstraint("CK_FinancialOperation_ResultShape", """
                ([State] <> 2 AND [OriginalPaymentId] IS NULL AND [ResultPaymentId] IS NULL
                    AND [ResultRefundId] IS NULL AND [ResultCancellationId] IS NULL
                    AND ([State] <> 4 OR [ResultCode] = 'financial_operation_abandoned'))
                OR
                ([State] = 2 AND [ResultCode] IS NOT NULL AND (
                    ([Kind] = 1 AND [ResultCode] = 'payment_recorded' AND [ResultPaymentId] IS NOT NULL
                        AND [OriginalPaymentId] IS NULL AND [ResultRefundId] IS NULL AND [ResultCancellationId] IS NULL)
                    OR ([Kind] = 2 AND [ResultCode] = 'refund_recorded' AND [ResultRefundId] IS NOT NULL
                        AND [OriginalPaymentId] IS NULL AND [ResultPaymentId] IS NULL AND [ResultCancellationId] IS NULL)
                    OR ([Kind] = 3 AND [ResultCode] = 'reservation_cancelled' AND [ResultCancellationId] IS NOT NULL
                        AND [OriginalPaymentId] IS NULL AND [ResultPaymentId] IS NULL AND [ResultRefundId] IS NULL)
                    OR ([Kind] = 4 AND [ResultCode] = 'payment_corrected' AND [OriginalPaymentId] IS NOT NULL
                        AND [ResultPaymentId] IS NOT NULL AND [OriginalPaymentId] <> [ResultPaymentId]
                        AND [ResultRefundId] IS NULL AND [ResultCancellationId] IS NULL)
                    OR ([Kind] = 5 AND [ResultCode] = 'payment_reversed' AND [OriginalPaymentId] IS NOT NULL
                        AND [ResultPaymentId] IS NULL AND [ResultRefundId] IS NULL AND [ResultCancellationId] IS NULL)))
                """);
        });
        builder.HasKey(row => row.Id);
        builder.Property(row => row.Id).ValueGeneratedNever();
        builder.Property(row => row.CreationOrder).UseIdentityColumn();
        builder.Property(row => row.OrganizationId).IsConcurrencyToken();
        builder.Property(row => row.Fingerprint).HasColumnType("binary(32)").IsRequired();
        builder.Property(row => row.CancellationBasis).HasColumnType("binary(12)");
        builder.Property(row => row.PreparedIntent).HasColumnType("nvarchar(max)");
        builder.Property(row => row.CreatedAt).HasColumnType("datetime2(7)");
        builder.Property(row => row.CompletedAt).HasColumnType("datetime2(7)");
        builder.Property(row => row.ResultCode).HasMaxLength(80).IsUnicode(false);
        builder.Property(row => row.RowVersion).IsRowVersion().IsRequired();

        builder.HasOne<Reservation>().WithMany().HasForeignKey(row => new { row.OrganizationId, row.ReservationId })
            .HasPrincipalKey(row => new { row.OrganizationId, row.Id }).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(row => row.InitiatedBy).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(row => row.ResolvedBy).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<ReservationPayment>().WithMany()
            .HasForeignKey(row => new { row.OrganizationId, row.OriginalPaymentId, row.ReservationId })
            .HasPrincipalKey(row => new { row.OrganizationId, row.Id, row.ReservationId }).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<ReservationPayment>().WithMany()
            .HasForeignKey(row => new { row.OrganizationId, row.ResultPaymentId, row.ReservationId })
            .HasPrincipalKey(row => new { row.OrganizationId, row.Id, row.ReservationId }).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<ReservationRefund>().WithMany()
            .HasForeignKey(row => new { row.OrganizationId, row.ResultRefundId, row.ReservationId })
            .HasPrincipalKey(row => new { row.OrganizationId, row.Id, row.ReservationId }).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<ReservationCancellation>().WithMany()
            .HasForeignKey(row => new { row.OrganizationId, row.ResultCancellationId, row.ReservationId })
            .HasPrincipalKey(row => new { row.OrganizationId, row.Id, row.ReservationId }).OnDelete(DeleteBehavior.NoAction);

        builder.HasIndex(row => new { row.OrganizationId, row.ReservationId, row.ClientRequestId })
            .IsUnique().HasDatabaseName(ClientIdentityIndex);
        builder.HasIndex(row => new { row.OrganizationId, row.ReservationId }, ActiveIndex)
            .IsUnique().HasFilter("[State] = 1");
        builder.HasIndex(row => new { row.OrganizationId, row.ReservationId, row.CreationOrder })
            .IsDescending(false, false, true);
        builder.HasIndex(row => new { row.OrganizationId, row.ReservationId, row.CompletedAt, row.Id })
            .IsDescending(false, false, true, true).HasFilter("[CompletedAt] IS NOT NULL");
    }
}
