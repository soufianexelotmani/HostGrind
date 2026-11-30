using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using HostGrid.Api.DTOs.Booking;
using HostGrid.Api.Entities.Booking;
using HostGrid.Api.Entities.Finance;
using HostGrid.Api.Repositories;
using HostGrid.Api.Security;
using FinancialOperationKindInternal = HostGrid.Api.Entities.Finance.FinancialOperationKind;
using FinancialOperationStateInternal = HostGrid.Api.Entities.Finance.FinancialOperationState;
using FinancialOperationResultInternal = HostGrid.Api.Entities.Finance.FinancialOperationResult;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
namespace HostGrid.Api.Services;

internal sealed record FinancialOperationObservation(Guid OrganizationId, Guid ReservationId, string ReservationVersion,
    string? LatestOperationVersion, string? LatestPaymentVersion, string? LatestRefundVersion);

internal sealed record FinancialOperationCursor(DateTime CompletedAt, Guid OperationId);

public sealed class DurableFinancialOperations(ReservationRepository repository, AuthenticationRepository locks,
    PortfolioAccess access, TokenService sessions, AuthenticatedTenantContext tenant, AvailabilityTransactions availability,
    PaymentManagement payments, RefundManagement refunds, CancellationManagement cancellations, PortfolioAudit audit,
    TimeProvider clock, IServiceScopeFactory scopes)
{
    private HostGrid.Api.Data.HostGridDbContext Db => repository.Database;
    private DbSet<FinancialOperation> Operations => Db.Set<FinancialOperation>();
    internal Guid OrganizationId => access.OrganizationId;

    internal Task<FinancialOperationObservation> ObserveAsync(Guid reservationId, CancellationToken token)
        => WithFinancialLockAsync(reservationId, ObservationLockedAsync, token);

    internal async Task<FinancialOperation> PrepareAsync(Guid reservationId, Guid clientRequestId, FinancialOperationKindInternal kind,
        FinancialOperationIntent intent, FinancialOperationObservation observed, CancellationToken token)
    {
        if (clientRequestId == Guid.Empty)
            throw InvalidIntent();
        FinancialOperationIntent normalized;
        try
        {
            FinancialOperationIntentCodec.Serialize(kind, intent);
            normalized = FinancialRequestFingerprint.Normalize(intent);
        }
        catch (ArgumentException)
        {
            throw InvalidIntent();
        }

        return await WithFinancialLockAsync(reservationId, async (reservation, cancellation) =>
        {
            var existing = await Operations.AsNoTracking().SingleOrDefaultAsync(row =>
                row.ReservationId == reservationId && row.ClientRequestId == clientRequestId, cancellation);
            if (existing is not null)
            {
                if (existing.InitiatedBy != access.Actor)
                    throw new SecurityRequestException(403, "The request identity belongs to another manager.");
                if (existing.Kind != kind || existing.FingerprintVersion != FinancialRequestFingerprint.Version
                    || !CryptographicOperations.FixedTimeEquals(existing.Fingerprint,
                        FinancialRequestFingerprint.Compute(kind, normalized, StoredBasis(existing))))
                    throw FinancialIdempotency.Conflict();
                return existing;
            }

            await FinancialMutationGuard.EnsureClearAsync(Db, reservationId, cancellation);
            if (await ObservationLockedAsync(reservation, cancellation) != observed)
                throw new SecurityRequestException(409, "Review the current reservation before preparing a new operation.",
                    "financial_context_stale");

            var now = clock.GetUtcNow();
            var basis = kind == FinancialOperationKindInternal.CancelReservation ? Basis(reservation, now) : (CancellationOperationBasis?)null;
            var operation = FinancialOperation.Prepare(Guid.NewGuid(), reservation.OrganizationId, reservationId,
                clientRequestId, access.Actor, kind, FinancialRequestFingerprint.Compute(kind, normalized, basis),
                FinancialRequestFingerprint.Version, normalized, now.UtcDateTime, basis);
            Operations.Add(operation);
            audit.Record("financial_operation_prepared", "FinancialOperation", operation.Id);
            await Db.SaveChangesAsync(cancellation);
            return operation;
        }, token);
    }

    internal async Task<FinancialOperation> ExecuteAsync(Guid reservationId, Guid operationId, CancellationToken token)
    {
        try
        {
            return await WithOperationLockAsync(reservationId, operationId,
                (row, cancellation) => ExecuteLockedAsync(row, operationId, cancellation), token);
        }
        catch (SecurityRequestException error) when (error.Code is "financial_commit_unknown" or "availability_commit_unknown")
        {
            var resolved = await ResolveCommitAsync(reservationId, operationId);
            EnsureInitiator(resolved);
            return resolved.State is FinancialOperationStateInternal.Succeeded or FinancialOperationStateInternal.DefinitivelyRejected
                ? resolved : throw Terminal();
        }
    }

    internal async Task<FinancialOperation> AbandonAsync(Guid reservationId, Guid operationId, CancellationToken token)
    {
        try
        {
            return await WithFinancialLockAsync(reservationId, async (_, cancellation) =>
            {
                var operation = await FindAsync(reservationId, operationId, tracking: true, cancellation);
                if (operation.State == FinancialOperationStateInternal.AbandonedBeforeExecution)
                    return operation;
                if (operation.State != FinancialOperationStateInternal.Prepared)
                    throw Terminal();

                // Execute holds this same transaction-owned lock through commit and can write only from Prepared.
                operation.MarkAbandoned(access.Actor, clock.GetUtcNow().UtcDateTime);
                audit.Record("financial_operation_abandoned", "FinancialOperation", operation.Id);
                await Db.SaveChangesAsync(cancellation);
                return operation;
            }, token);
        }
        catch (SecurityRequestException error) when (error.Code == "financial_commit_unknown")
        {
            var resolved = await ResolveCommitAsync(reservationId, operationId);
            return resolved.State == FinancialOperationStateInternal.AbandonedBeforeExecution ? resolved : throw Terminal();
        }
    }

    internal async Task<FinancialOperationStatusResponse> StatusAsync(Guid reservationId, Guid operationId, bool includeIntent,
        CancellationToken token)
    {
        await EnsureCurrentManagerAsync(token);
        var reservation = await ReadReservationAsync(reservationId, token);
        await access.PropertyAsync(reservation.PropertyId, true, token, tracking: false);
        var operation = await FindAsync(reservationId, operationId, tracking: true, token);
        // The initiating Manager receives the minimal typed intent while Prepared; other authorized Managers
        // receive a redacted status without the recovery intent.
        var intent = operation.State == FinancialOperationStateInternal.Prepared && includeIntent && operation.InitiatedBy == access.Actor
            ? ToPublicIntent(operation.ReadIntent())
            : null;
        return ToStatusResponse(operation, intent);
    }

    internal async Task<FinancialOperationDiscoveryResponse> DiscoverAsync(Guid reservationId, int requestedLimit, string? before,
        CancellationToken token)
    {
        await EnsureCurrentManagerAsync(token);
        var reservation = await ReadReservationAsync(reservationId, token);
        await access.PropertyAsync(reservation.PropertyId, true, token, tracking: false);
        var observed = await ObservationLockedAsync(reservation, token);

        var limit = Math.Clamp(requestedLimit, 1, 50);
        var windowStart = DateTime.UtcNow.AddDays(-90);
        var query = Operations.AsNoTracking()
            .Where(row => row.ReservationId == reservationId)
            .Where(row => row.State != FinancialOperationStateInternal.Prepared && row.CompletedAt != null)
            .Where(row => row.CompletedAt >= windowStart);
        var boundary = DecodeCursor(before);
        if (boundary is not null)
            query = query.Where(row => row.CompletedAt < boundary.CompletedAt || (row.CompletedAt == boundary.CompletedAt && row.Id < boundary.OperationId));
        var candidates = await query.OrderByDescending(row => row.CompletedAt).ThenByDescending(row => row.Id).Take(limit + 1).ToListAsync(token);
        var hasMore = candidates.Count > limit;
        var page = hasMore ? candidates.Take(limit).ToArray() : candidates.ToArray();
        var recent = page.Select(operation => ToStatusResponse(operation)).ToArray();
        // Cursor is the last (oldest) item returned on this descending page; the next page is strictly older.
        var nextCursor = hasMore && page.Length > 0 ? EncodeCursor(page[page.Length - 1]) : null;

        var activeRows = await Operations.AsNoTracking()
            .Where(row => row.ReservationId == reservationId && row.State == FinancialOperationStateInternal.Prepared)
            .OrderByDescending(row => row.CreationOrder)
            .ThenByDescending(row => row.Id)
            .Take(1)
            .ToListAsync(token);
        var active = activeRows.Select(operation => ToStatusResponse(operation)).ToArray();

        return new FinancialOperationDiscoveryResponse(active, recent, nextCursor?.ToString(), ToContext(observed));
    }

    private async Task<FinancialOperation> ExecuteLockedAsync(Reservation reservation, Guid operationId, CancellationToken token)
    {
        var operation = await FindAsync(reservation.Id, operationId, tracking: true, token);
        EnsureInitiator(operation);
        if (operation.State is FinancialOperationStateInternal.Succeeded or FinancialOperationStateInternal.DefinitivelyRejected)
            return operation;
        if (operation.State != FinancialOperationStateInternal.Prepared)
            throw Terminal();

        var transaction = Db.Database.CurrentTransaction
            ?? throw new InvalidOperationException("Financial execution requires an enclosing transaction.");
        const string savepoint = "BeforeFinancialMutation";
        if (transaction.SupportsSavepoints)
            await transaction.CreateSavepointAsync(savepoint, token);

        try
        {
            var result = await ApplyAsync(reservation, operation, token);
            operation.Succeed(access.Actor, clock.GetUtcNow().UtcDateTime, result);
            audit.Record("financial_operation_succeeded", "FinancialOperation", operation.Id);
        }
        catch (SecurityRequestException error) when (transaction.SupportsSavepoints && IsDefinitive(error))
        {
            await transaction.RollbackToSavepointAsync(savepoint, token);
            Db.ChangeTracker.Clear();
            operation = await FindAsync(reservation.Id, operationId, tracking: true, token);
            operation.Reject(access.Actor, clock.GetUtcNow().UtcDateTime, error.Code!);
            audit.Record("financial_operation_rejected", "FinancialOperation", operation.Id);
        }
        await Db.SaveChangesAsync(token);
        return operation;
    }

    private async Task<FinancialOperation> WithOperationLockAsync(Guid reservationId, Guid operationId,
        Func<Reservation, CancellationToken, Task<FinancialOperation>> work, CancellationToken token)
    {
        await EnsureCurrentManagerAsync(token);
        var reservation = await ReadReservationAsync(reservationId, token);
        await access.PropertyAsync(reservation.PropertyId, true, token, tracking: false);
        var operation = await FindAsync(reservationId, operationId, tracking: false, token);
        if (operation.Kind != FinancialOperationKindInternal.CancelReservation)
            return await WithFinancialLockAsync(reservationId, work, token);

        FinancialOperation? result = null;
        await availability.ExecuteAsync([reservation.PropertyId], async _ =>
        {
            await locks.LockFinancialAsync(reservationId, token);
            var row = await LoadLockedReservationAsync(reservationId, token);
            if (row.PropertyId != reservation.PropertyId)
                throw AvailabilityTransactions.Stale();
            result = await work(row, token);
        }, token);
        return result ?? throw new InvalidOperationException("The cancellation transaction did not return a result.");
    }

    private async Task<FinancialOperationResultInternal> ApplyAsync(Reservation row, FinancialOperation operation, CancellationToken token)
    {
        switch (operation.ReadIntent())
        {
            case PaymentOperationIntent payment:
                var recorded = await payments.CreateLockedAsync(row, FinancialRequestFingerprint.ToWrite(payment), null, token);
                return new PaymentOperationResult(recorded.Id);
            case RefundOperationIntent refund:
                var settled = await refunds.CreateLockedAsync(row, FinancialRequestFingerprint.ToWrite(refund), null, token);
                return new RefundOperationResult(settled.Id);
            case CancellationOperationIntent cancellation:
                var now = clock.GetUtcNow();
                if (FinancialRequestFingerprint.EffectiveReleaseDate(cancellation, Basis(row, now)) !=
                    FinancialRequestFingerprint.EffectiveReleaseDate(cancellation, StoredBasis(operation)!.Value))
                    throw new SecurityRequestException(409, "The effective release date changed. Review the cancellation again.",
                        "availability_stale");
                var cancelled = await cancellations.CancelLockedAsync(row, FinancialRequestFingerprint.ToWrite(cancellation), now, token);
                return new CancellationOperationResult(cancelled.Id);
            case CorrectionOperationIntent correction:
                var replacement = await payments.CorrectLockedAsync(row, correction.PaymentId,
                    FinancialRequestFingerprint.ToWrite(correction.Replacement), correction.Reason, token);
                audit.Record("payment_reversed", "Reservation", row.Id, newValues: System.Text.Json.JsonSerializer.Serialize(
                    new { FinancialOperationId = operation.Id, PaymentId = correction.PaymentId }));
                return new CorrectionOperationResult(correction.PaymentId, replacement.Id);
            case ReversalOperationIntent reversal:
                await payments.ReverseLockedAsync(row, reversal.PaymentId, reversal.Reason, token);
                return new ReversalOperationResult(reversal.PaymentId);
            default:
                throw new InvalidOperationException("Unsupported prepared financial operation.");
        }
    }

    private async Task<T> WithFinancialLockAsync<T>(Guid reservationId, Func<Reservation, CancellationToken, Task<T>> work,
        CancellationToken token)
    {
        await EnsureCurrentManagerAsync(token);
        var scope = await ReadReservationAsync(reservationId, token);
        await access.PropertyAsync(scope.PropertyId, true, token, tracking: false);
        try
        {
            await using var transaction = await Db.Database.BeginTransactionAsync(token);
            await locks.LockFinancialAsync(reservationId, token);
            var row = await LoadLockedReservationAsync(reservationId, token);
            var result = await work(row, token);
            token.ThrowIfCancellationRequested();
            try
            {
                await transaction.CommitAsync(token);
            }
            catch (Exception error) when (error is SqlException or InvalidOperationException or OperationCanceledException)
            {
                throw CommitUnknown();
            }
            return result;
        }
        catch (Exception error)
        {
            Db.ChangeTracker.Clear();
            if (error.GetBaseException() is SqlException sql && (sql.IsTransient || sql.Number is -2 or 1205 or 1222))
                throw new SecurityRequestException(503, "Reservation finances are temporarily unavailable.", "financial_database_busy");
            throw;
        }
    }

    private async Task<FinancialOperation> ResolveCommitAsync(Guid reservationId, Guid operationId)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        await using var scope = scopes.CreateAsyncScope();
        var services = scope.ServiceProvider;
        services.GetRequiredService<AuthenticatedTenantContext>().Authorize(access.OrganizationId, tenant.Membership);
        var fresh = services.GetRequiredService<DurableFinancialOperations>();
        try
        {
            return await fresh.WithOperationLockAsync(reservationId, operationId, async (_, token) =>
            {
                var operation = await fresh.FindAsync(reservationId, operationId, tracking: false, token);
                return operation.State != FinancialOperationStateInternal.Prepared ? operation : throw CommitUnknown();
            }, timeout.Token);
        }
        catch (Exception error) when (error is OperationCanceledException or SqlException or SecurityRequestException { Status: 503 })
        {
            throw CommitUnknown();
        }
    }

    private void EnsureInitiator(FinancialOperation operation)
    {
        if (operation.InitiatedBy != access.Actor)
            throw new SecurityRequestException(403, "Only the initiating manager may execute this operation.",
                "financial_operation_execute_forbidden");
    }

    internal FinancialOperationStatusResponse ToStatusResponse(FinancialOperation operation, FinancialOperationIntentRequest? intent = null)
        => new(operation.Id, (HostGrid.Api.DTOs.Booking.FinancialOperationKind)operation.Kind, (HostGrid.Api.DTOs.Booking.FinancialOperationState)operation.State, operation.CreatedAt,
            operation.CompletedAt, operation.ResultCode, ToResult(operation), intent);

    internal FinancialOperationStatusResponse ToPreparedStatusResponse(FinancialOperation operation)
        => ToStatusResponse(operation, operation.State == FinancialOperationStateInternal.Prepared ? ToPublicIntent(operation.ReadIntent()) : null);

    internal FinancialOperationIntentRequest ToPublicIntent(FinancialOperationIntent intent)
        => intent switch
        {
            PaymentOperationIntent payment => new PaymentOperationIntentRequest(payment.Amount, payment.Currency, payment.PaidOn, payment.Method, payment.Receiver, payment.Reference, payment.Notes, payment.EvidenceFileId, payment.Intent),
            RefundOperationIntent refund => new RefundOperationIntentRequest(refund.Amount, refund.Currency, refund.RefundedOn, refund.Method, refund.Payer, refund.Reason, refund.Reference, refund.EvidenceFileId, refund.PaymentId),
            CancellationOperationIntent cancellation => new CancellationOperationIntentRequest(cancellation.Version, cancellation.Initiator, cancellation.Reason, cancellation.RetainedFee, cancellation.ActualPlatformFees, cancellation.ReleaseRemainingNights, cancellation.ReleaseDate, cancellation.AcknowledgedWarnings),
            CorrectionOperationIntent correction => new CorrectionOperationIntentRequest(correction.PaymentId, new CorrectionReplacementRequest(correction.Replacement.Amount, correction.Replacement.Currency, correction.Replacement.PaidOn, correction.Replacement.Method, correction.Replacement.Receiver, correction.Replacement.Reference, correction.Replacement.EvidenceFileId, correction.Replacement.Intent), correction.Reason),
            ReversalOperationIntent reversal => new ReversalOperationIntentRequest(reversal.PaymentId, reversal.Reason),
            _ => throw new InvalidOperationException("Unsupported prepared financial operation intent.")
        };

    internal FinancialOperationIntent MapIntent(FinancialOperationIntentRequest request)
        => request switch
        {
            PaymentOperationIntentRequest payment => new PaymentOperationIntent(payment.Amount, payment.Currency, payment.PaidOn, payment.Method, payment.Receiver, payment.Reference, payment.Notes, payment.EvidenceFileId, payment.Intent),
            RefundOperationIntentRequest refund => new RefundOperationIntent(refund.Amount, refund.Currency, refund.RefundedOn, refund.Method, refund.Payer, refund.Reason, refund.Reference, refund.EvidenceFileId, refund.PaymentId),
            CancellationOperationIntentRequest cancellation => new CancellationOperationIntent(cancellation.Version, cancellation.Initiator, cancellation.Reason, cancellation.RetainedFee, cancellation.ActualPlatformFees, cancellation.ReleaseRemainingNights, cancellation.ReleaseDate, cancellation.AcknowledgedWarnings?.ToArray() ?? Array.Empty<string>()),
            CorrectionOperationIntentRequest correction => new CorrectionOperationIntent(correction.PaymentId, new CorrectionReplacement(correction.Replacement.Amount, correction.Replacement.Currency, correction.Replacement.PaidOn, correction.Replacement.Method, correction.Replacement.Receiver, correction.Replacement.Reference, correction.Replacement.EvidenceFileId, correction.Replacement.Intent), correction.Reason),
            ReversalOperationIntentRequest reversal => new ReversalOperationIntent(reversal.PaymentId, reversal.Reason),
            _ => throw InvalidIntent()
        };

    private static FinancialOperationContext ToContext(FinancialOperationObservation observation)
        => new(observation.ReservationVersion, observation.LatestOperationVersion, observation.LatestPaymentVersion, observation.LatestRefundVersion);

    private static HostGrid.Api.DTOs.Booking.FinancialOperationResult? ToResult(FinancialOperation operation)
    {
        if (operation.State != FinancialOperationStateInternal.Succeeded || operation.ResultCode is null) return null;
        return operation.ResultCode switch
        {
            "payment_recorded" => new() { PaymentId = operation.ResultPaymentId, ReplacementPaymentId = operation.ResultPaymentId },
            "refund_recorded" => new() { RefundId = operation.ResultRefundId },
            "reservation_cancelled" => new() { CancellationId = operation.ResultCancellationId },
            "payment_corrected" => new() { OriginalPaymentId = operation.OriginalPaymentId, ReplacementPaymentId = operation.ResultPaymentId },
            "payment_reversed" => new() { OriginalPaymentId = operation.OriginalPaymentId },
            _ => new()
        };
    }

    private static FinancialOperationCursor EncodeCursor(FinancialOperation operation)
        => new(operation.CompletedAt!.Value, operation.Id);

    private static FinancialOperationCursor? DecodeCursor(string? before)
    {
        if (string.IsNullOrWhiteSpace(before)) return null;
        try
        {
            var raw = Encoding.UTF8.GetString(Convert.FromBase64String(before));
            var separator = raw.LastIndexOf('|');
            if (separator < 0 || !long.TryParse(raw[..separator], NumberStyles.Integer, CultureInfo.InvariantCulture, out var ticks)
                || !Guid.TryParse(raw[(separator + 1)..], out var operationId)) return null;
            return new FinancialOperationCursor(new DateTime(ticks, DateTimeKind.Utc), operationId);
        }
        catch (Exception error) when (error is FormatException or ArgumentOutOfRangeException)
        {
            return null;
        }
    }

    private async Task EnsureCurrentManagerAsync(CancellationToken token)
    {
        access.EnsureBookingManager();
        var account = await sessions.ValidateAsync(access.User, token);
        if (account is null)
            throw new SecurityRequestException(401, "The session is unavailable.");
        if (!account.Memberships.Any(member => member.OrganizationId == access.OrganizationId
            && member.Role == CurrentUserService.Manager))
            throw new SecurityRequestException(403, "Booking management requires an organization Manager.");
    }

    private async Task<Reservation> LoadLockedReservationAsync(Guid id, CancellationToken token)
    {
        if (Db.ChangeTracker.HasChanges())
            throw new InvalidOperationException("Durable financial operations require a clean unit of work.");
        Db.ChangeTracker.Clear();
        await EnsureCurrentManagerAsync(token);
        var row = await repository.Reservations.SingleOrDefaultAsync(item => item.Id == id, token) ?? throw Missing();
        await access.PropertyAsync(row.PropertyId, true, token, tracking: false);
        return row;
    }

    private async Task<Reservation> ReadReservationAsync(Guid id, CancellationToken token)
        => await repository.Reservations.AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, token) ?? throw Missing();

    private async Task<FinancialOperation> FindAsync(Guid reservationId, Guid operationId, bool tracking, CancellationToken token)
    {
        var query = tracking ? Operations : Operations.AsNoTracking();
        var operation = await query.SingleOrDefaultAsync(row => row.Id == operationId && row.ReservationId == reservationId, token)
            ?? throw new SecurityRequestException(404, "Financial operation not found.", "financial_operation_not_found");
        if (tracking)
            await Db.Entry(operation).ReloadAsync(token);
        return operation;
    }

    private async Task<FinancialOperationObservation> ObservationLockedAsync(Reservation reservation, CancellationToken token)
    {
        var latest = await Operations.AsNoTracking().Where(row => row.ReservationId == reservation.Id)
            .OrderByDescending(row => row.CreationOrder).Select(row => row.RowVersion).FirstOrDefaultAsync(token);
        var payment = await Db.Set<ReservationPayment>().AsNoTracking().Where(row => row.ReservationId == reservation.Id)
            .OrderByDescending(row => row.RowVersion).Select(row => row.RowVersion).FirstOrDefaultAsync(token);
        var refund = await Db.Set<ReservationRefund>().AsNoTracking().Where(row => row.ReservationId == reservation.Id)
            .OrderByDescending(row => row.RowVersion).Select(row => row.RowVersion).FirstOrDefaultAsync(token);
        return new(reservation.OrganizationId, reservation.Id, Convert.ToBase64String(reservation.RowVersion),
            Version(latest), Version(payment), Version(refund));
    }

    private static string? Version(byte[]? value) => value is null ? null : Convert.ToBase64String(value);

    private static CancellationOperationBasis Basis(Reservation reservation, DateTimeOffset time)
        => new(reservation.CheckInDate, reservation.CheckOutDate, PropertyAvailability.BusinessDate(time));

    private static CancellationOperationBasis? StoredBasis(FinancialOperation operation)
        => operation.CancellationBasis is { } basis ? CancellationOperationBasis.Decode(basis) : null;

    private static bool IsDefinitive(SecurityRequestException error) => error.Code is
        "payment_amount_invalid" or "payment_currency_invalid" or "payment_method_invalid" or "payment_recipient_invalid"
        or "payment_date_invalid" or "payment_intent_invalid" or "payment_intent_required" or "financial_transfer_not_supported"
        or "payment_not_allowed" or "financial_entitlement_unknown" or "payment_overpayment" or "refund_amount_invalid"
        or "refund_currency_invalid" or "refund_reason_required" or "refund_date_invalid" or "refund_exceeds_eligible"
        or "payment_not_found" or "payment_already_reversed" or "payment_correction_reason_required"
        or "payment_reversal_reason_required" or "payment_linked_to_refund" or "payment_would_invalidate_refunds"
        or "financial_period_closed" or "availability_stale" or "availability_release_invalid"
        or "reservation_cancellation_not_allowed" or "cancellation_reason_required" or "cancellation_initiator_required"
        or "cancellation_retained_fee_invalid" or "cancellation_platform_fees_invalid"
        or "cancellation_platform_fees_exceed_revenue" or "cancellation_commission_snapshot_required"
        or "financial_evidence_invalid" or "financial_evidence_unreadable" or "financial_evidence_reused";

    private static SecurityRequestException InvalidIntent() =>
        new(400, "Invalid financial operation identity or intent.", "financial_operation_invalid");
    private static SecurityRequestException Missing() => new(404, "Reservation not found.", "reservation_not_found");
    private static SecurityRequestException Terminal() =>
        new(409, "This operation is already resolved.", "financial_operation_terminal");
    private static SecurityRequestException CommitUnknown() =>
        new(503, "The operation outcome could not be confirmed. Recover it before retrying.", "financial_commit_unknown");
}
