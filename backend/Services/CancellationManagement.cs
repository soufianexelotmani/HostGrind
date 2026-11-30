using System.Text.Json;
using HostGrid.Api.DTOs.Booking;
using HostGrid.Api.Entities.Booking;
using HostGrid.Api.Entities.System;
using HostGrid.Api.Enums;
using HostGrid.Api.Repositories;
using HostGrid.Api.Security;
using Microsoft.EntityFrameworkCore;

namespace HostGrid.Api.Services;

public sealed class CancellationManagement
{
    private readonly ReservationRepository repository;
    private readonly AvailabilityTransactions transactions;
    private readonly PropertyAvailability availability;
    private readonly AuthenticationRepository locks;
    private readonly PortfolioRepository portfolio;
    private readonly PortfolioAccess access;
    private readonly PortfolioAudit audit;
    private readonly TimeProvider clock;

    internal CancellationManagement(ReservationRepository repository, AvailabilityTransactions transactions,
        PropertyAvailability availability, AuthenticationRepository locks, PortfolioRepository portfolio,
        PortfolioAccess access, PortfolioAudit audit, TimeProvider clock)
        => (this.repository, this.transactions, this.availability, this.locks, this.portfolio, this.access, this.audit, this.clock) =
            (repository, transactions, availability, locks, portfolio, access, audit, clock);

    internal async Task<CancellationView> CancelAsync(Guid reservationId, CancellationWrite input, CancellationToken token)
    {
        access.EnsureBookingManager();
        var propertyId = await repository.Reservations.AsNoTracking().Where(r => r.Id == reservationId)
            .Select(r => (Guid?)r.PropertyId).SingleOrDefaultAsync(token) ?? throw Missing();
        await transactions.ExecuteAsync([propertyId], async properties =>
        {
            await locks.LockFinancialAsync(reservationId, token);
            var row = await repository.Reservations.SingleOrDefaultAsync(r => r.Id == reservationId, token) ?? throw Missing();
            if (row.PropertyId != propertyId) throw AvailabilityTransactions.Stale();
            if (row.Status == ReservationStatus.Cancelled)
            {
                var existing = await repository.Database.Set<ReservationCancellation>().AsNoTracking()
                    .SingleOrDefaultAsync(c => c.ReservationId == reservationId, token);
                if (existing is not null)
                {
                    await ValidateReplayAsync(row, existing, input, token);
                    return;
                }
            }
            await FinancialMutationGuard.EnsureClearAsync(repository.Database, reservationId, token);
            throw FinancialMutationGuard.PreparationRequired();
        }, token);

        var cancellation = await repository.Database.Set<ReservationCancellation>().AsNoTracking().SingleAsync(c => c.ReservationId == reservationId, token);
        return ToView(cancellation);
    }

    internal async Task<ReservationCancellation> CancelLockedAsync(Reservation row, CancellationWrite input,
        DateTimeOffset now, CancellationToken token)
    {
        if (input.Version is not { Length: 8 } || !row.RowVersion.SequenceEqual(input.Version))
            throw AvailabilityTransactions.Stale();
        if (row.Status is not (ReservationStatus.Pending or ReservationStatus.Confirmed))
            throw new SecurityRequestException(409, "This reservation cannot be cancelled.", "reservation_cancellation_not_allowed");
        if (string.IsNullOrWhiteSpace(input.Reason))
            throw new SecurityRequestException(400, "A cancellation reason is required.", "cancellation_reason_required");
        if (input.Initiator is not { } initiator || !Enum.IsDefined(initiator))
            throw new SecurityRequestException(400, "A valid cancellation initiator is required.", "cancellation_initiator_required");
        if (input.RetainedFee < 0) throw new SecurityRequestException(400, "Retained fee cannot be negative.", "cancellation_retained_fee_invalid");
        if (input.ActualPlatformFees is < 0)
            throw new SecurityRequestException(400, "Platform fees cannot be negative.", "cancellation_platform_fees_invalid");
        if (input.ActualPlatformFees > input.RetainedFee)
            throw new SecurityRequestException(409, "Platform fees exceed retained revenue.", "cancellation_platform_fees_exceed_revenue");
        if (row.Status == ReservationStatus.Pending && row.CommissionRateSnapshot is null && input.RetainedFee > 0m)
            throw new SecurityRequestException(409, "Retained fees require an original commission snapshot.", "cancellation_commission_snapshot_required");
        if (await portfolio.HasClosedPeriodAsync(row.PropertyId, new(row.CheckInDate, row.CheckOutDate), token))
            throw new SecurityRequestException(409, "This change affects a closed financial period.", "financial_period_closed");

        decimal? netRevenue = null, commission = null;
        if (row.CommissionRateSnapshot is { } rate)
        {
            var platformFees = input.ActualPlatformFees ?? 0m;
            netRevenue = input.RetainedFee - platformFees;
            commission = decimal.Round(netRevenue.Value * rate / 100m, 2, MidpointRounding.AwayFromZero);
        }

        var payments = await repository.Database.Set<ReservationPayment>().Where(p => p.ReservationId == row.Id && !p.IsReversed).ToListAsync(token);
        var refunds = await repository.Database.Set<ReservationRefund>().Where(r => r.ReservationId == row.Id && !r.IsReversed).ToListAsync(token);
        var effectivePayments = payments.Sum(p => p.Amount);
        var effectiveRefunds = refunds.Sum(r => r.Amount);
        var netCash = effectivePayments - effectiveRefunds;
        decimal? outstanding = null, refundPayable = null;
        if (input.RetainedFee > 0 || netCash > 0)
        {
            outstanding = input.RetainedFee - netCash; if (outstanding < 0) { refundPayable = -outstanding.Value; outstanding = 0; }
        }

        var releasedFrom = EffectiveReleaseDate(row, input, now);
        if (releasedFrom.HasValue) await availability.ReleaseNightsAsync(row, releasedFrom.Value, now, token);

        var oldStatus = row.Status;
        row.Status = ReservationStatus.Cancelled;
        row.PaymentStatus = FinancialPaymentStatus.Derive(input.RetainedFee, effectivePayments, effectiveRefunds);
        var cancellation = new ReservationCancellation
        {
            Id = Guid.NewGuid(),
            OrganizationId = row.OrganizationId,
            ReservationId = row.Id,
            Initiator = initiator,
            Reason = input.Reason.Trim(),
            CancelledAt = now.UtcDateTime,
            RecordedAt = now.UtcDateTime,
            RecordedBy = access.Actor,
            RetainedFee = input.RetainedFee,
            ActualPlatformFees = input.ActualPlatformFees,
            NetCancellationRevenue = netRevenue,
            CancellationCommission = commission,
            OutstandingBalance = outstanding,
            RefundPayable = refundPayable,
            AvailabilityReleasedFrom = releasedFrom,
        };
        repository.Database.Add(cancellation);

        repository.Database.Add(new ReservationStatusHistory
        {
            OrganizationId = row.OrganizationId, ReservationId = row.Id, ActorId = access.Actor,
            OldStatus = oldStatus,
            NewStatus = ReservationStatus.Cancelled, ActionCode = "cancelled", EffectiveAt = now.UtcDateTime,
            ChangedAt = now.UtcDateTime, Reason = input.Reason.Trim(), ReleasedFrom = releasedFrom,
            AcknowledgedWarnings = input.AcknowledgedWarnings is null ? null : string.Join(",", input.AcknowledgedWarnings),
        });

        row.UpdatedAt = now.UtcDateTime;
        audit.Record("reservation_cancelled", "Reservation", row.Id, newValues:
            JsonSerializer.Serialize(new ReplayDetails(input.ReleaseRemainingNights, NormalizeWarnings(input.AcknowledgedWarnings))));
        return cancellation;
    }

    private async Task ValidateReplayAsync(Reservation row, ReservationCancellation existing, CancellationWrite input,
        CancellationToken token)
    {
        // The migration populated sentinel values for metadata that the old table never captured.
        var migrated = existing.RecordedAt == default && existing.RecordedBy == Guid.Empty;
        var originalTime = new DateTimeOffset(DateTime.SpecifyKind(existing.CancelledAt, DateTimeKind.Utc));
        if (!string.Equals(existing.Reason.Trim(), input.Reason?.Trim(), StringComparison.Ordinal) ||
            existing.RetainedFee != input.RetainedFee ||
            (!migrated && (existing.Initiator != input.Initiator || existing.ActualPlatformFees != input.ActualPlatformFees)) ||
            existing.AvailabilityReleasedFrom != EffectiveReleaseDate(row, input, originalTime))
            throw FinancialIdempotency.Conflict();

        var details = await repository.Database.Set<AuditLog>().AsNoTracking()
            .Where(a => a.ResourceId == row.Id && a.Action == "reservation_cancelled" && a.NewValuesJson != null)
            .Select(a => a.NewValuesJson).SingleOrDefaultAsync(token);
        var warnings = NormalizeWarnings(input.AcknowledgedWarnings);
        if (details is not null)
        {
            var original = JsonSerializer.Deserialize<ReplayDetails>(details)!;
            if (original.ReleaseRemainingNights != input.ReleaseRemainingNights || !original.Warnings.SequenceEqual(warnings))
                throw FinancialIdempotency.Conflict();
            return;
        }

        var history = await repository.Database.Set<ReservationStatusHistory>().AsNoTracking()
            .Where(h => h.ReservationId == row.Id && h.ActionCode == "cancelled")
            .Select(h => new { h.AcknowledgedWarnings }).SingleOrDefaultAsync(token);
        if (history is not null && !NormalizeWarnings(history.AcknowledgedWarnings?.Split(',')).SequenceEqual(warnings))
            throw FinancialIdempotency.Conflict();
    }

    private static DateOnly? EffectiveReleaseDate(Reservation row, CancellationWrite input, DateTimeOffset reference)
        => EffectiveReleaseDate(row.CheckInDate, row.CheckOutDate, input.ReleaseRemainingNights, input.ReleaseDate,
            PropertyAvailability.BusinessDate(reference));

    internal static DateOnly? EffectiveReleaseDate(DateOnly checkIn, DateOnly checkOut, bool releaseRemainingNights,
        DateOnly? releaseDate, DateOnly today)
    {
        if (!releaseRemainingNights) return null;
        var release = releaseDate ?? (today > checkIn ? today : checkIn);
        if (release < checkIn) release = checkIn;
        return release < checkOut ? release : null;
    }

    internal static string[] NormalizeWarnings(IReadOnlyList<string>? warnings)
        => (warnings ?? []).Where(value => !string.IsNullOrWhiteSpace(value)).Select(value => value.Trim())
            .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();

    private sealed record ReplayDetails(bool ReleaseRemainingNights, string[] Warnings);

    internal async Task<CancellationView?> GetAsync(Guid reservationId, CancellationToken token)
    {
        access.EnsureBookingManager();
        var row = await repository.Reservations.AsNoTracking().SingleOrDefaultAsync(r => r.Id == reservationId, token) ?? throw Missing();
        await access.PropertyAsync(row.PropertyId, false, token, tracking: false);
        var c = await repository.Database.Set<ReservationCancellation>().AsNoTracking().SingleOrDefaultAsync(x => x.ReservationId == reservationId, token);
        return c is null ? null : ToView(c);
    }

    private static CancellationView ToView(ReservationCancellation c) => new(c.Id, c.Initiator, c.Reason, c.CancelledAt,
        c.RecordedAt, c.RecordedBy, c.RetainedFee, c.ActualPlatformFees, c.NetCancellationRevenue,
        c.CancellationCommission, c.OutstandingBalance, c.RefundPayable, c.AvailabilityReleasedFrom);

    private static SecurityRequestException Missing() => new(404, "Reservation not found.", "reservation_not_found");
}
