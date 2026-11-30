using HostGrid.Api.DTOs.Booking;
using HostGrid.Api.Entities.Booking;
using HostGrid.Api.Enums;
using HostGrid.Api.Repositories;
using HostGrid.Api.Security;
using Microsoft.EntityFrameworkCore;

namespace HostGrid.Api.Services;

public sealed class RefundManagement
{
    private readonly ReservationRepository repository;
    private readonly AuthenticationRepository locks;
    private readonly PortfolioAccess access;
    private readonly PortfolioAudit audit;
    private readonly FinancialEvidence evidence;
    private readonly TimeProvider clock;
    private readonly PortfolioRepository portfolio;

    internal RefundManagement(ReservationRepository repository, AuthenticationRepository locks, PortfolioAccess access,
        PortfolioAudit audit, FinancialEvidence evidence, TimeProvider clock, PortfolioRepository portfolio)
        => (this.repository, this.locks, this.access, this.audit, this.evidence, this.clock, this.portfolio) =
            (repository, locks, access, audit, evidence, clock, portfolio);

    internal async Task<IReadOnlyList<RefundView>> ListAsync(Guid reservationId, int page, int size, CancellationToken token)
    {
        var row = await repository.Reservations.AsNoTracking().SingleOrDefaultAsync(r => r.Id == reservationId, token) ?? throw Missing();
        await access.PropertyAsync(row.PropertyId, false, token, tracking: false);
        return await repository.Database.Set<ReservationRefund>().AsNoTracking()
            .Where(r => r.ReservationId == reservationId)
            .OrderByDescending(r => r.RecordedAt).ThenByDescending(r => r.Id)
            .Skip((page - 1) * size).Take(size)
            .Select(r => ToView(r)).ToListAsync(token);
    }

    internal async Task<RefundView> CreateAsync(Guid reservationId, RefundWrite input, CancellationToken token)
    {
        access.EnsureBookingManager();
        var reservation = await repository.Reservations.SingleOrDefaultAsync(r => r.Id == reservationId, token) ?? throw Missing();
        await access.PropertyAsync(reservation.PropertyId, true, token, tracking: false);

        await using var transaction = await repository.Database.Database.BeginTransactionAsync(token);
        await locks.LockFinancialAsync(reservation.Id, token);
        await repository.Database.Entry(reservation).ReloadAsync(token);
        if (repository.Database.Entry(reservation).State == EntityState.Detached) throw Missing();
        await access.PropertyAsync(reservation.PropertyId, true, token, tracking: false);

        var key = FinancialIdempotency.NormalizeKey(input.IdempotencyKey);
        if (key is not null)
        {
            var existing = await repository.Database.Set<ReservationRefund>().AsNoTracking()
                .SingleOrDefaultAsync(r => r.ReservationId == reservation.Id && r.IdempotencyKey == key, token);
            if (existing is not null)
            {
                if (existing.Amount != input.Amount || existing.Currency != input.Currency ||
                    existing.RefundedOn != input.RefundedOn || existing.Method != input.Method ||
                    existing.Payer != input.Payer || existing.Reason != FinancialIdempotency.NormalizeText(input.Reason) ||
                    existing.Reference != FinancialIdempotency.NormalizeText(input.Reference) || existing.PaymentId != input.PaymentId ||
                    await evidence.OriginalReferenceAsync(reservation.Id, existing.Id, existing.EvidenceFileId, "refund_evidence_attached", token) != input.EvidenceFileId)
                    throw new SecurityRequestException(409, "Idempotency key reused with different content.", "idempotency_conflict");
                await transaction.CommitAsync(token);
                return ToView(existing);
            }
        }

        await FinancialMutationGuard.EnsureClearAsync(repository.Database, reservation.Id, token);
        throw FinancialMutationGuard.PreparationRequired();
    }

    internal async Task<RefundView> CreateLockedAsync(Reservation reservation, RefundWrite input,
        string? key, CancellationToken token)
    {
        if (input.Amount <= 0) throw new SecurityRequestException(400, "Refund amount must be positive.", "refund_amount_invalid");
        if (input.Currency != "MAD") throw new SecurityRequestException(400, "Unsupported currency.", "refund_currency_invalid");
        if (string.IsNullOrWhiteSpace(input.Reason)) throw new SecurityRequestException(400, "A refund reason is required.", "refund_reason_required");
        if (input.RefundedOn > DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime)) throw new SecurityRequestException(400, "Refund date cannot be in the future.", "refund_date_invalid");

        await portfolio.RequireOpenCashDateAsync(reservation.PropertyId, input.RefundedOn, token);
        await evidence.ValidateReferenceAsync(input.EvidenceFileId, null, null, token);
        if (input.PaymentId is Guid sourceId)
        {
            var source = await repository.Database.Set<ReservationPayment>().AsNoTracking()
                .SingleOrDefaultAsync(p => p.Id == sourceId && p.ReservationId == reservation.Id, token);
            if (source is null) throw new SecurityRequestException(404, "Payment not found.", "payment_not_found");
            if (source.IsReversed)
                throw new SecurityRequestException(409, "The linked payment is reversed.", "payment_already_reversed");
        }

        var payments = await repository.Database.Set<ReservationPayment>().Where(p => p.ReservationId == reservation.Id && !p.IsReversed).ToListAsync(token);
        var refunds = await repository.Database.Set<ReservationRefund>().Where(r => r.ReservationId == reservation.Id && !r.IsReversed).ToListAsync(token);
        var effectivePayments = payments.Sum(p => p.Amount);
        var effectiveRefunds = refunds.Sum(r => r.Amount);
        var cancellation = await repository.Database.Set<ReservationCancellation>().AsNoTracking()
            .SingleOrDefaultAsync(c => c.ReservationId == reservation.Id, token);
        var entitlement = cancellation?.RetainedFee ??
            reservation.GrossAmount;
        if (entitlement is null) throw PaymentManagement.UnknownEntitlement();
        var refundable = Math.Max(0m, effectivePayments - effectiveRefunds - entitlement.Value);
        if (input.Amount > refundable)
            throw new SecurityRequestException(409, "Refund exceeds the eligible refundable amount.", "refund_exceeds_eligible");

        var refund = new ReservationRefund
        {
            OrganizationId = reservation.OrganizationId,
            ReservationId = reservation.Id,
            PaymentId = input.PaymentId,
            Amount = input.Amount,
            Currency = input.Currency,
            RefundedOn = input.RefundedOn,
            RecordedAt = clock.GetUtcNow().UtcDateTime,
            RecordedBy = access.Actor,
            Payer = input.Payer,
            Method = input.Method,
            Reason = input.Reason.Trim(),
            Reference = FinancialIdempotency.NormalizeText(input.Reference),
            EvidenceFileId = input.EvidenceFileId,
            IdempotencyKey = key,
        };
        repository.Database.Add(refund);
        await FinancialIdempotency.SaveNewAsync(repository.Database, "IX_ReservationRefund_OrganizationId_ReservationId_IdempotencyKey", token);
        reservation.PaymentStatus = FinancialPaymentStatus.Derive(entitlement, effectivePayments, effectiveRefunds + refund.Amount);
        audit.Record("refund_recorded", "Reservation", reservation.Id);
        await repository.Database.SaveChangesAsync(token);
        return ToView(refund);
    }

    private static RefundView ToView(ReservationRefund r) => new(r.Id, r.Amount, r.Currency, r.RefundedOn, r.RecordedAt,
        r.RecordedBy, r.Payer, r.Method, r.Reason, r.Reference, r.EvidenceFileId, r.IsReversed, r.ReversedByRefundId,
        r.RowVersion);

    private static SecurityRequestException Missing() => new(404, "Reservation not found.", "reservation_not_found");
}
