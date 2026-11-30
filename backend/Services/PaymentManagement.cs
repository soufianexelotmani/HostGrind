using HostGrid.Api.DTOs.Booking;
using HostGrid.Api.Entities.Booking;
using HostGrid.Api.Enums;
using HostGrid.Api.Repositories;
using HostGrid.Api.Security;
using Microsoft.EntityFrameworkCore;

namespace HostGrid.Api.Services;

public sealed class PaymentManagement
{
    private readonly ReservationRepository repository;
    private readonly AuthenticationRepository locks;
    private readonly PortfolioAccess access;
    private readonly PortfolioAudit audit;
    private readonly FinancialEvidence evidence;
    private readonly TimeProvider clock;
    private readonly PortfolioRepository portfolio;

    internal PaymentManagement(ReservationRepository repository, AuthenticationRepository locks, PortfolioAccess access,
        PortfolioAudit audit, FinancialEvidence evidence, TimeProvider clock, PortfolioRepository portfolio)
        => (this.repository, this.locks, this.access, this.audit, this.evidence, this.clock, this.portfolio) =
            (repository, locks, access, audit, evidence, clock, portfolio);

    internal async Task<IReadOnlyList<PaymentView>> ListAsync(Guid reservationId, int page, int size, CancellationToken token)
    {
        var row = await repository.Reservations.AsNoTracking().SingleOrDefaultAsync(r => r.Id == reservationId, token)
            ?? throw Missing();
        await access.PropertyAsync(row.PropertyId, false, token, tracking: false);
        var items = await repository.Database.Set<ReservationPayment>().AsNoTracking()
            .Where(p => p.ReservationId == reservationId)
            .OrderByDescending(p => p.RecordedAt).ThenByDescending(p => p.Id)
            .Skip((page - 1) * size).Take(size)
            .Select(p => ToView(p)).ToListAsync(token);
        return items;
    }

    internal async Task<PaymentView> CreateAsync(Guid reservationId, PaymentWrite input, CancellationToken token)
    {
        access.EnsureBookingManager();
        var reservation = await repository.Reservations.SingleOrDefaultAsync(r => r.Id == reservationId, token)
            ?? throw Missing();
        await access.PropertyAsync(reservation.PropertyId, true, token, tracking: false);

        await using var transaction = await repository.Database.Database.BeginTransactionAsync(token);
        await locks.LockFinancialAsync(reservation.Id, token);
        await repository.Database.Entry(reservation).ReloadAsync(token);
        if (repository.Database.Entry(reservation).State == EntityState.Detached) throw Missing();
        await access.PropertyAsync(reservation.PropertyId, true, token, tracking: false);

        ValidateDeclaredIntent(input);
        var key = FinancialIdempotency.NormalizeKey(input.IdempotencyKey);
        if (key is not null)
        {
            var existing = await repository.Database.Set<ReservationPayment>().AsNoTracking()
                .SingleOrDefaultAsync(p => p.ReservationId == reservation.Id && p.IdempotencyKey == key, token);
            if (existing is not null)
            {
                // Historical rows never recorded an intent. A transfer declaration can never match one.
                if (input.Intent == PaymentIntent.ExistingFundsTransfer)
                    throw FinancialIdempotency.Conflict();
                if (existing.Amount != input.Amount || existing.Currency != input.Currency ||
                    existing.PaidOn != input.PaidOn || existing.Method != input.Method ||
                    existing.Receiver != input.Receiver || existing.Reference != FinancialIdempotency.NormalizeText(input.Reference) ||
                    existing.Notes != FinancialIdempotency.NormalizeText(input.Notes) ||
                    await evidence.OriginalReferenceAsync(reservation.Id, existing.Id, existing.EvidenceFileId, "payment_evidence_attached", token) != input.EvidenceFileId)
                    throw new SecurityRequestException(409, "Idempotency key reused with different content.", "idempotency_conflict");
                await transaction.CommitAsync(token);
                return ToView(existing);
            }
        }

        await FinancialMutationGuard.EnsureClearAsync(repository.Database, reservation.Id, token);
        throw FinancialMutationGuard.PreparationRequired();
    }

    internal async Task<PaymentView> CreateLockedAsync(Reservation reservation, PaymentWrite input,
        string? key, CancellationToken token)
    {
        if (input.Amount <= 0) throw new SecurityRequestException(400, "Payment amount must be positive.", "payment_amount_invalid");
        if (input.Currency != "MAD") throw new SecurityRequestException(400, "Unsupported currency.", "payment_currency_invalid");
        if (!Enum.IsDefined(input.Method)) throw new SecurityRequestException(400, "Unsupported payment method.", "payment_method_invalid");
        if (!Enum.IsDefined(input.Receiver)) throw new SecurityRequestException(400, "Unsupported funds recipient.", "payment_recipient_invalid");
        if (input.PaidOn > DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime)) throw new SecurityRequestException(400, "Payment date cannot be in the future.", "payment_date_invalid");
        ValidateNewIntent(input);

        if (reservation.Status is ReservationStatus.NoShow or ReservationStatus.Cancelled)
            throw new SecurityRequestException(409, "Payments are not accepted for this reservation status.", "payment_not_allowed");

        await portfolio.RequireOpenCashDateAsync(reservation.PropertyId, input.PaidOn, token);
        await evidence.ValidateReferenceAsync(input.EvidenceFileId, null, null, token);

        var outstanding = await OutstandingBalanceAsync(reservation, token);
        if (outstanding is null) throw UnknownEntitlement();
        if (input.Amount > outstanding.Value)
            throw new SecurityRequestException(409, "Payment exceeds the outstanding balance.", "payment_overpayment");

        var payment = new ReservationPayment
        {
            OrganizationId = reservation.OrganizationId,
            ReservationId = reservation.Id,
            Amount = input.Amount,
            Currency = input.Currency,
            PaidOn = input.PaidOn,
            RecordedAt = clock.GetUtcNow().UtcDateTime,
            RecordedBy = access.Actor,
            Receiver = input.Receiver,
            Method = input.Method,
            Reference = FinancialIdempotency.NormalizeText(input.Reference),
            Notes = FinancialIdempotency.NormalizeText(input.Notes),
            EvidenceFileId = input.EvidenceFileId,
            IdempotencyKey = key,
        };
        repository.Database.Add(payment);
        await FinancialIdempotency.SaveNewAsync(repository.Database, "IX_ReservationPayment_OrganizationId_ReservationId_IdempotencyKey", token);
        await RecomputePaymentStatusAsync(reservation, token);
        audit.Record("payment_recorded", "Reservation", reservation.Id);
        await repository.Database.SaveChangesAsync(token);
        return ToView(payment);
    }

    internal async Task<PaymentView> CorrectAsync(Guid reservationId, Guid paymentId, PaymentWrite replacement, string reason, CancellationToken token)
    {
        access.EnsureBookingManager();
        var reservation = await repository.Reservations.SingleOrDefaultAsync(r => r.Id == reservationId, token) ?? throw Missing();
        await access.PropertyAsync(reservation.PropertyId, true, token, tracking: false);

        await using var transaction = await repository.Database.Database.BeginTransactionAsync(token);
        await locks.LockFinancialAsync(reservation.Id, token);
        await repository.Database.Entry(reservation).ReloadAsync(token);
        if (repository.Database.Entry(reservation).State == EntityState.Detached) throw Missing();
        await access.PropertyAsync(reservation.PropertyId, true, token, tracking: false);

        await FinancialMutationGuard.EnsureClearAsync(repository.Database, reservation.Id, token);
        throw FinancialMutationGuard.PreparationRequired();
    }

    internal async Task<PaymentView> CorrectLockedAsync(Reservation reservation, Guid paymentId, PaymentWrite replacement,
        string reason, CancellationToken token)
    {
        var original = await repository.Database.Set<ReservationPayment>().SingleOrDefaultAsync(p => p.Id == paymentId && p.ReservationId == reservation.Id, token)
            ?? throw new SecurityRequestException(404, "Payment not found.", "payment_not_found");
        if (original.IsReversed) throw new SecurityRequestException(409, "Payment is already reversed.", "payment_already_reversed");
        ValidateDeclaredIntent(replacement);
        ValidateNewIntent(replacement);
        if (string.IsNullOrWhiteSpace(reason)) throw new SecurityRequestException(400, "A correction reason is required.", "payment_correction_reason_required");
        if (replacement.Amount <= 0) throw new SecurityRequestException(400, "Replacement amount must be positive.", "payment_amount_invalid");
        await portfolio.RequireOpenCashDateAsync(reservation.PropertyId, original.PaidOn, token);
        await portfolio.RequireOpenCashDateAsync(reservation.PropertyId, replacement.PaidOn, token);
        var increase = replacement.Amount - original.Amount;
        if (increase > 0m)
        {
            var outstanding = await OutstandingBalanceAsync(reservation, token) ?? throw UnknownEntitlement();
            if (increase > outstanding)
                throw new SecurityRequestException(409, "The increase exceeds the outstanding balance.", "payment_overpayment");
        }
        await ProtectExistingRefundsAsync(original, replacement.Amount, token);
        await evidence.ValidateReferenceAsync(replacement.EvidenceFileId, original.Id, null, token);

        original.IsReversed = true;
        var replacementPayment = new ReservationPayment
        {
            Id = Guid.NewGuid(),
            OrganizationId = reservation.OrganizationId,
            ReservationId = reservation.Id,
            Amount = replacement.Amount,
            Currency = replacement.Currency,
            PaidOn = replacement.PaidOn,
            RecordedAt = clock.GetUtcNow().UtcDateTime,
            RecordedBy = access.Actor,
            Receiver = replacement.Receiver,
            Method = replacement.Method,
            Reference = FinancialIdempotency.NormalizeText(replacement.Reference),
            Notes = "Correction of " + original.Id + ": " + reason.Trim(),
            ReversesPaymentId = original.Id,
            EvidenceFileId = replacement.EvidenceFileId,
        };
        repository.Database.Add(replacementPayment);
        original.ReplacedByPaymentId = replacementPayment.Id;
        await repository.Database.SaveChangesAsync(token);
        await RecomputePaymentStatusAsync(reservation, token);
        audit.Record("payment_corrected", "Reservation", reservation.Id);
        await repository.Database.SaveChangesAsync(token);
        return ToView(replacementPayment);
    }

    internal async Task ReverseAsync(Guid reservationId, Guid paymentId, string reason, CancellationToken token)
    {
        access.EnsureBookingManager();
        var reservation = await repository.Reservations.SingleOrDefaultAsync(r => r.Id == reservationId, token) ?? throw Missing();
        await access.PropertyAsync(reservation.PropertyId, true, token, tracking: false);

        await using var transaction = await repository.Database.Database.BeginTransactionAsync(token);
        await locks.LockFinancialAsync(reservation.Id, token);
        await repository.Database.Entry(reservation).ReloadAsync(token);
        if (repository.Database.Entry(reservation).State == EntityState.Detached) throw Missing();
        await access.PropertyAsync(reservation.PropertyId, true, token, tracking: false);
        await FinancialMutationGuard.EnsureClearAsync(repository.Database, reservation.Id, token);
        throw FinancialMutationGuard.PreparationRequired();
    }

    internal async Task ReverseLockedAsync(Reservation reservation, Guid paymentId, string reason,
        CancellationToken token)
    {
        var payment = await repository.Database.Set<ReservationPayment>().SingleOrDefaultAsync(p => p.Id == paymentId && p.ReservationId == reservation.Id, token)
            ?? throw new SecurityRequestException(404, "Payment not found.", "payment_not_found");
        if (payment.IsReversed) throw new SecurityRequestException(409, "Payment is already reversed.", "payment_already_reversed");
        if (string.IsNullOrWhiteSpace(reason)) throw new SecurityRequestException(400, "A reversal reason is required.", "payment_reversal_reason_required");

        await portfolio.RequireOpenCashDateAsync(reservation.PropertyId, payment.PaidOn, token);
        await ProtectExistingRefundsAsync(payment, 0m, token);
        payment.IsReversed = true;
        await repository.Database.SaveChangesAsync(token);
        await RecomputePaymentStatusAsync(reservation, token);
        audit.Record("payment_reversed", "Reservation", reservation.Id);
        await repository.Database.SaveChangesAsync(token);
    }

    internal async Task<FinancialSummaryView> SummaryAsync(Guid reservationId, CancellationToken token)
    {
        var reservation = await repository.Reservations.AsNoTracking().SingleOrDefaultAsync(r => r.Id == reservationId, token) ?? throw Missing();
        await access.PropertyAsync(reservation.PropertyId, false, token, tracking: false);
        var payments = await repository.Database.Set<ReservationPayment>().AsNoTracking().Where(p => p.ReservationId == reservationId).ToListAsync(token);
        var refunds = await repository.Database.Set<ReservationRefund>().AsNoTracking().Where(r => r.ReservationId == reservationId).ToListAsync(token);
        var effectivePayments = payments.Where(p => !p.IsReversed).Sum(p => p.Amount);
        var effectiveRefunds = refunds.Where(r => !r.IsReversed).Sum(r => r.Amount);
        var netCash = effectivePayments - effectiveRefunds;
        decimal? guestDue;
        var cancellation = await repository.Database.Set<ReservationCancellation>().AsNoTracking().SingleOrDefaultAsync(c => c.ReservationId == reservation.Id, token);
        if (cancellation is not null) guestDue = cancellation.RetainedFee;
        else guestDue = reservation.GrossAmount;
        decimal? outstanding = guestDue is decimal due ? Math.Max(due - netCash, 0m) : null;
        decimal? refundPayable = guestDue is decimal entitlement ? Math.Max(netCash - entitlement, 0m) : null;
        var currentRevenue = cancellation is null ? reservation.NetPlatformRevenue : cancellation.NetCancellationRevenue;
        var commissionAmount = cancellation is null ? reservation.CommissionAmount : cancellation.CancellationCommission;
        var ownerShare = currentRevenue - commissionAmount;
        var verified = guestDue.HasValue;
        return new FinancialSummaryView(
            reservation.GrossAmount, reservation.PlatformFees, reservation.NetPlatformRevenue,
            reservation.CommissionRateSnapshot, commissionAmount, effectivePayments, effectiveRefunds, netCash,
            guestDue, outstanding, refundPayable, FinancialPaymentStatus.Derive(guestDue, effectivePayments, effectiveRefunds), verified,
            verified ? null : "Guest balance cannot be verified from the stored revenue model.",
            ownerShare, currentRevenue, reservation.CommissionAmount);
    }

    private async Task<decimal?> OutstandingBalanceAsync(Reservation reservation, CancellationToken token)
    {
        var payments = await repository.Database.Set<ReservationPayment>().AsNoTracking().Where(p => p.ReservationId == reservation.Id && !p.IsReversed).ToListAsync(token);
        var refunds = await repository.Database.Set<ReservationRefund>().AsNoTracking().Where(r => r.ReservationId == reservation.Id && !r.IsReversed).ToListAsync(token);
        var netCash = payments.Sum(p => p.Amount) - refunds.Sum(r => r.Amount);
        decimal? guestDue;
        var cancellation = await repository.Database.Set<ReservationCancellation>().AsNoTracking().SingleOrDefaultAsync(c => c.ReservationId == reservation.Id, token);
        if (cancellation is not null) guestDue = cancellation.RetainedFee;
        else guestDue = reservation.GrossAmount;
        if (!guestDue.HasValue) return null;
        var outstanding = guestDue.Value - netCash;
        return outstanding > 0 ? outstanding : 0m;
    }

    private async Task RecomputePaymentStatusAsync(Reservation reservation, CancellationToken token)
    {
        var payments = await repository.Database.Set<ReservationPayment>().Where(p => p.ReservationId == reservation.Id).ToListAsync(token);
        var refunds = await repository.Database.Set<ReservationRefund>().Where(r => r.ReservationId == reservation.Id).ToListAsync(token);
        var effectivePayments = payments.Where(p => !p.IsReversed).Sum(p => p.Amount);
        var effectiveRefunds = refunds.Where(r => !r.IsReversed).Sum(r => r.Amount);
        decimal? guestDue;
        var cancellation = await repository.Database.Set<ReservationCancellation>().AsNoTracking().SingleOrDefaultAsync(c => c.ReservationId == reservation.Id, token);
        if (cancellation is not null) guestDue = cancellation.RetainedFee;
        else guestDue = reservation.GrossAmount;
        reservation.PaymentStatus = FinancialPaymentStatus.Derive(guestDue, effectivePayments, effectiveRefunds);
    }

    private static void ValidateDeclaredIntent(PaymentWrite input)
    {
        if (input.Intent is { } intent && !Enum.IsDefined(intent))
            throw new SecurityRequestException(400, "Unsupported payment intent.", "payment_intent_invalid");
    }

    private static void ValidateNewIntent(PaymentWrite input)
    {
        if (input.Intent == PaymentIntent.ExistingFundsTransfer)
            throw new SecurityRequestException(409,
                "Transfers of existing funds are not supported on the guest payment endpoint.",
                "financial_transfer_not_supported");
        if (input.Method == PaymentMethod.PlatformPayout && input.Intent is null)
            throw new SecurityRequestException(400, "Platform payout payments require an explicit intent.",
                "payment_intent_required");
    }

    private async Task ProtectExistingRefundsAsync(ReservationPayment payment, decimal replacement, CancellationToken token)
    {
        var refunds = repository.Database.Set<ReservationRefund>()
            .Where(r => r.ReservationId == payment.ReservationId && !r.IsReversed);
        if (await refunds.AnyAsync(r => r.PaymentId == payment.Id, token))
            throw new SecurityRequestException(409, "The payment is linked to an active refund.", "payment_linked_to_refund");
        var refunded = await refunds.SumAsync(r => r.Amount, token);
        var otherPayments = await repository.Database.Set<ReservationPayment>()
            .Where(p => p.ReservationId == payment.ReservationId && p.Id != payment.Id && !p.IsReversed)
            .SumAsync(p => p.Amount, token);
        if (otherPayments + replacement < refunded)
            throw new SecurityRequestException(409, "Remaining receipts would not cover recorded refunds.", "payment_would_invalidate_refunds");
    }

    internal static SecurityRequestException UnknownEntitlement()
        => new(409, "Guest entitlement is unknown.", "financial_entitlement_unknown");

    private static PaymentView ToView(ReservationPayment p) => new(p.Id, p.Amount, p.Currency, p.PaidOn, p.RecordedAt,
        p.RecordedBy, p.Method, p.Receiver, p.Reference, p.Notes, p.EvidenceFileId, p.IsReversed,
        p.ReversesPaymentId, p.ReplacedByPaymentId, p.RowVersion);

    private static SecurityRequestException Missing() => new(404, "Reservation not found.", "reservation_not_found");
}
