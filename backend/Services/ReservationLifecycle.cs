using HostGrid.Api.DTOs.Booking;
using HostGrid.Api.DTOs.Properties;
using HostGrid.Api.Entities.Booking;
using HostGrid.Api.Entities.Property;
using HostGrid.Api.Enums;
using HostGrid.Api.Repositories;
using HostGrid.Api.Security;
using Microsoft.EntityFrameworkCore;

namespace HostGrid.Api.Services;

public sealed class ReservationLifecycle
{
    private readonly ReservationRepository repository;
    private readonly AvailabilityTransactions transactions;
    private readonly PropertyAvailability availability;
    private readonly ReservationConfirmation confirmation;
    private readonly PortfolioAccess access;
    private readonly PortfolioAudit audit;
    private readonly TimeProvider clock;
    private readonly ReservationPricing pricing;
    private readonly PropertyPricing quotes;
    private readonly AuthenticationRepository locks;

    internal ReservationLifecycle(ReservationRepository repository, AvailabilityTransactions transactions,
        PropertyAvailability availability, ReservationConfirmation confirmation, PortfolioAccess access, PortfolioAudit audit,
        TimeProvider clock, ReservationPricing pricing, PropertyPricing quotes, AuthenticationRepository locks)
        => (this.repository, this.transactions, this.availability, this.confirmation, this.access, this.audit, this.clock,
            this.pricing, this.quotes, this.locks) = (repository, transactions, availability, confirmation, access, audit, clock,
            pricing, quotes, locks);

    internal async Task<ReservationLifecycleView> GetAsync(Guid id, CancellationToken token)
    {
        var row = await FindAsync(id, token);
        var property = await access.PropertyAsync(row.PropertyId, false, token, tracking: false);
        var day = PropertyAvailability.BusinessDate(clock.GetUtcNow());
        var actions = ReservationLifecycleRules.Allowed(row.Status).Where(action => action switch
        {
            ReservationAction.Confirm => property.Status == PropertyStatus.Active && row.CheckInDate >= day,
            ReservationAction.CheckIn => row.CheckInDate <= day && day < row.CheckOutDate && CanCheckIn(property),
            ReservationAction.NoShow => row.CheckInDate <= day,
            ReservationAction.Release => row.AvailabilityReleasedFrom is null && day < row.CheckOutDate &&
                (row.Status == ReservationStatus.NoShow || row.ActualCheckOutAt is not null),
            ReservationAction.Extend => property.Status == PropertyStatus.Active && day <= row.CheckOutDate &&
                row.CommissionRateSnapshot is not null,
            ReservationAction.Cancel => property.Status == PropertyStatus.Active,
            _ => true
        }).Select(ActionName).ToArray();
        IReadOnlyList<string> warnings = row.Status switch
        {
            ReservationStatus.CheckedIn => await DepartureWarningsAsync(row, day, token),
            ReservationStatus.Confirmed when !CanCheckIn(property) => ["property_check_in_unavailable"],
            ReservationStatus.Confirmed when property.OperationalStatus is OperationalStatus.Cleaning or OperationalStatus.NeedsCleaning
                => ["property_cleaning"],
            ReservationStatus.Pending when await repository.Database.Set<ReservationPayment>()
                .AnyAsync(payment => payment.ReservationId == row.Id, token) => ["existing_payments_preserved"],
            _ => []
        };
        return new(actions, warnings, day, Utc(row.ActualCheckInAt), Utc(row.ActualCheckOutAt),
            row.AvailabilityReleasedFrom, Utc(row.AvailabilityReleasedAt), row.AvailabilityReleaseReason);
    }

    internal async Task<Page<ReservationLifecycleEvent>> HistoryAsync(Guid id, int page, int size, CancellationToken token)
    {
        var row = await FindAsync(id, token);
        await access.PropertyAsync(row.PropertyId, false, token, tracking: false);
        return await PortfolioRepository.PageAsync(repository.Database.Set<ReservationStatusHistory>().AsNoTracking()
            .Where(history => history.ReservationId == id).OrderByDescending(history => history.ChangedAt).ThenByDescending(history => history.Id)
            .Select(history => new ReservationLifecycleEvent(history.Id, history.ActionCode, history.OldStatus,
                history.NewStatus, history.ActorId, history.ChangedAt, history.EffectiveAt, history.Reason,
                history.TimestampReason, history.AcknowledgedWarnings, history.ReleasedFrom)), page, size, token);
    }

    private static string ActionName(ReservationAction action) => action switch
    {
        ReservationAction.CheckIn => "check-in",
        ReservationAction.CheckOut => "check-out",
        ReservationAction.NoShow => "no-show",
        ReservationAction.EarlyCheckout => "early-checkout",
        _ => action.ToString().ToLowerInvariant()
    };

    private static DateTimeOffset? Utc(DateTime? value) => value is DateTime time ? new DateTimeOffset(time, TimeSpan.Zero) : null;

    private static bool CanCheckIn(Property property) => property.Status == PropertyStatus.Active &&
        property.OperationalStatus is not (OperationalStatus.Maintenance or OperationalStatus.Unavailable);

    internal Task ConfirmAsync(Guid id, ConfirmReservation request, CancellationToken token)
        => ExecuteAsync(id, request.Version, ReservationAction.Confirm, async (row, property) =>
        {
            await availability.ValidateBookingAsync(property, new(row.CheckInDate, row.CheckOutDate),
                row.Adults, row.Children, row.Id, token);
            await ValidateAcceptedPricesAsync(row, token);
            await confirmation.ConfirmAsync(row, token);
            ReservationConfirmation.RecordAmount(row);
            RecordTransition(row, ReservationStatus.Pending, "confirmed", row.ConfirmedAt!.Value, row.ConfirmedAt.Value);
        }, token);

    internal Task ExpireAsync(Guid id, ExpireReservation request, CancellationToken token)
        => ExecuteAsync(id, request.Version, ReservationAction.Expire, async (row, _) =>
        {
            var now = clock.GetUtcNow();
            var today = PropertyAvailability.BusinessDate(now);
            var firstRemainingNight = today > row.CheckInDate ? today : row.CheckInDate;
            if (firstRemainingNight < row.CheckOutDate)
                await availability.ProtectDatesAsync(row.PropertyId, new(firstRemainingNight, row.CheckOutDate), token);
            row.Status = ReservationLifecycleRules.Next(row.Status, ReservationAction.Expire);
            await RefreshPaymentStatusAsync(row, 0m, token);
            repository.Database.Add(new ReservationCancellation { OrganizationId = row.OrganizationId, ReservationId = row.Id,
                Reason = "PendingExpired", CancelledAt = now.UtcDateTime, RetainedFee = 0 });
            RecordTransition(row, ReservationStatus.Pending, "pending_expired", now.UtcDateTime, now.UtcDateTime,
                request.Reason.Trim(), firstRemainingNight < row.CheckOutDate ? firstRemainingNight : null);
            audit.Record("reservation_pending_expired", "Reservation", row.Id);
        }, token);

    internal Task CheckInAsync(Guid id, RecordStayEvent request, CancellationToken token)
        => ExecuteAsync(id, request.Version, ReservationAction.CheckIn, (row, property) =>
        {
            var now = clock.GetUtcNow();
            var actual = ActualTime(request.ActualAt, request.TimestampReason, now);
            var date = PropertyAvailability.BusinessDate(actual);
            if (row.ActualCheckInAt is not null || date < row.CheckInDate || date >= row.CheckOutDate)
                throw new SecurityRequestException(409, "Arrival must be within the reserved stay.", "reservation_arrival_outside_stay");
            if (!CanCheckIn(property))
                throw new SecurityRequestException(409, "The property is unavailable for check-in.", "reservation_check_in_property_unavailable");
            var warnings = property.OperationalStatus is OperationalStatus.Cleaning or OperationalStatus.NeedsCleaning
                ? new[] { "property_cleaning" } : [];
            var acknowledged = RequireWarnings(warnings, request.AcknowledgedWarnings);
            row.ActualCheckInAt = actual.UtcDateTime;
            row.Status = ReservationLifecycleRules.Next(row.Status, ReservationAction.CheckIn);
            RecordTransition(row, ReservationStatus.Confirmed, "checked_in", actual.UtcDateTime, now.UtcDateTime,
                warnings: acknowledged, timestampReason: request.TimestampReason?.Trim());
            audit.Record("reservation_checked_in", "Reservation", id);
            return Task.CompletedTask;
        }, token);

    internal Task CheckOutAsync(Guid id, RecordStayEvent request, CancellationToken token)
        => ExecuteAsync(id, request.Version, ReservationAction.CheckOut, async (row, _) =>
        {
            var now = clock.GetUtcNow();
            var actual = DepartureTime(row, request.ActualAt, request.TimestampReason, now);
            var departure = PropertyAvailability.BusinessDate(actual);
            if (departure < row.CheckOutDate)
                throw new SecurityRequestException(409, "Use early checkout for a departure before the reserved checkout date.",
                    "reservation_early_checkout_required");
            var warnings = await DepartureWarningsAsync(row, departure, token);
            var acknowledged = RequireWarnings(warnings, request.AcknowledgedWarnings);
            RecordDeparture(row, ReservationAction.CheckOut, "checked_out", actual, now, null, acknowledged,
                timestampReason: request.TimestampReason?.Trim());
        }, token);

    internal Task EarlyCheckoutAsync(Guid id, EarlyDeparture request, CancellationToken token)
        => ExecuteAsync(id, request.Version, ReservationAction.EarlyCheckout, async (row, _) =>
        {
            var now = clock.GetUtcNow();
            var actual = DepartureTime(row, request.ActualAt, request.TimestampReason, now);
            var departure = PropertyAvailability.BusinessDate(actual);
            if (departure >= row.CheckOutDate)
                throw new SecurityRequestException(409, "Use checkout on or after the reserved checkout date.",
                    "reservation_normal_checkout_required");
            var releasedFrom = ReleaseChoice(request.ReleaseRemainingNights, request.ReleaseDate);
            var acknowledged = RequireWarnings(await DepartureWarningsAsync(row, departure, token), request.AcknowledgedWarnings);
            RecordDeparture(row, ReservationAction.EarlyCheckout, "early_checkout", actual, now, request.Reason.Trim(),
                acknowledged, releasedFrom, request.TimestampReason?.Trim());
            if (releasedFrom is { } release)
                await ReleaseAsync(row, release, request.Reason, now, token);
        }, token);

    internal Task NoShowAsync(Guid id, DeclareNoShow request, CancellationToken token)
        => ExecuteAsync(id, request.Version, ReservationAction.NoShow, async (row, _) =>
        {
            var now = clock.GetUtcNow();
            var day = PropertyAvailability.BusinessDate(now);
            if (day < row.CheckInDate || row.ActualCheckInAt is not null)
                throw new SecurityRequestException(409, "NoShow is available from the reserved arrival date without a recorded arrival.",
                    "reservation_no_show_not_allowed");
            var release = ReleaseChoice(request.ReleaseRemainingNights, request.ReleaseDate);
            row.Status = ReservationLifecycleRules.Next(row.Status, ReservationAction.NoShow);
            if (release is { } firstNight)
                await ReleaseAsync(row, firstNight, request.Reason, now, token);
            RecordTransition(row, ReservationStatus.Confirmed, "no_show", now.UtcDateTime, now.UtcDateTime,
                request.Reason.Trim(), release);
            audit.Record("reservation_no_show", "Reservation", id);
        }, token);

    internal Task ReleaseAsync(Guid id, ReleaseReservationNights request, CancellationToken token)
        => ExecuteAsync(id, request.Version, ReservationAction.Release,
            (row, _) => ReleaseAsync(row, request.ReleaseDate, request.Reason, clock.GetUtcNow(), token), token);

    internal async Task<IReadOnlyList<AcceptedNight>> PreviewExtensionAsync(Guid id, StayExtensionPreview request, CancellationToken token)
    {
        var row = await FindAsync(id, token);
        ReservationLifecycleRules.Next(row.Status, ReservationAction.Extend);
        var property = await access.PropertyAsync(row.PropertyId, false, token, tracking: false);
        var added = ExtensionDates(row, request.NewCheckOutDate);
        await availability.ValidateBookingAsync(property, added, row.Adults, row.Children, row.Id, token);
        if (row.Source != BookingSource.Direct) return [];
        return (await quotes.PreviewAsync(property, added.CheckInDate, added.CheckOutDate, token))
            .Select(night => new AcceptedNight(night.Night, night.Amount, night.Source, night.RuleId, false)).ToArray();
    }

    internal Task ExtendAsync(Guid id, ExtendReservation request, CancellationToken token)
        => ExecuteAsync(id, request.Version, ReservationAction.Extend, async (row, property) =>
        {
            var added = ExtensionDates(row, request.NewCheckOutDate);
            await availability.ValidateBookingAsync(property, added, row.Adults, row.Children, row.Id, token);
            await availability.ProtectDatesAsync(row.PropertyId, new(row.CheckInDate, row.CheckOutDate), token, historical: true);
            if (row.CommissionRateSnapshot is null || row.CommissionAmount is null || await repository.Database
                    .Set<ReservationNight>().AnyAsync(night => night.ReservationId == row.Id, token))
                throw new SecurityRequestException(409, "This stay has protected or missing financial history.",
                    "reservation_extension_financial_history_protected");
            if (!request.AcceptAdditionalPricing || request.AdditionalPrices is not { } accepted ||
                accepted.Count != added.CheckOutDate.DayNumber - added.CheckInDate.DayNumber ||
                accepted.Any(night => night is null || night.Night < added.CheckInDate || night.Night >= added.CheckOutDate ||
                    !ReservationPricing.Money(night.Amount)))
                throw new SecurityRequestException(400, "Explicitly accept a price for every additional night.",
                    "reservation_extension_prices_required");
            var amount = accepted.Sum(night => night.Amount);
            if ((row.Source != BookingSource.Direct || request.IncrementalAmount is not null) && request.IncrementalAmount != amount ||
                row.RevenueInputMode == RevenueInputMode.NetDirect && request.IncrementalPlatformFees is not null ||
                request.IncrementalPlatformFees is decimal fees && (fees < 0 || fees > amount || decimal.Round(fees, 2) != fees) ||
                row.Source != BookingSource.Direct && row.RevenueInputMode == RevenueInputMode.GrossWithFees &&
                    request.IncrementalPlatformFees is null)
                throw new SecurityRequestException(400, "The incremental amount and fees must match the accepted pricing basis.",
                    "reservation_extension_amount_invalid");

            var prior = await ValidateAcceptedPricesAsync(row, token);
            var write = new ReservationWrite(row.PropertyId, row.GuestId, row.Source, row.ExternalBookingId, row.CheckInDate,
                request.NewCheckOutDate, row.Adults, row.Children, row.RevenueInputMode,
                row.GrossAmount + amount, row.PlatformFees + (request.IncrementalPlatformFees ?? 0),
                row.RevenueInputMode == RevenueInputMode.NetDirect ? row.NetPlatformRevenue + amount : null,
                row.Notes, false, true, accepted, request.Version);
            var revision = await pricing.AcceptAsync(property, write, prior, historical: false, token);
            var oldCheckout = row.CheckOutDate;
            row.CheckOutDate = request.NewCheckOutDate;
            row.GrossAmount = revision.GrossAmount;
            row.PlatformFees = revision.PlatformFees;
            row.NetPlatformRevenue = revision.NetAmount;
            ReservationConfirmation.RecordAmount(row);
            await RefreshPaymentStatusAsync(row, revision.GrossAmount, token);
            revision.OrganizationId = row.OrganizationId;
            revision.ReservationId = row.Id;
            revision.Number = prior.Number + 1;
            revision.CreatedAt = clock.GetUtcNow().UtcDateTime;
            revision.ActorId = access.Actor;
            foreach (var night in revision.Nights) night.OrganizationId = row.OrganizationId;
            repository.Revisions.Add(revision);
            audit.Record("reservation_stay_extended", "Reservation", id,
                System.Text.Json.JsonSerializer.Serialize(new { CheckOutDate = oldCheckout, NetAmount = prior.NetAmount }),
                System.Text.Json.JsonSerializer.Serialize(new { row.CheckOutDate, revision.NetAmount, revision.Number, Reason = request.Reason.Trim() }));
        }, token);

    private static StayDates ExtensionDates(Reservation row, DateOnly checkout)
    {
        if (checkout <= row.CheckOutDate || checkout.DayNumber - row.CheckInDate.DayNumber > 366)
            throw new SecurityRequestException(400, "Choose a later checkout date within a 366-night stay.",
                "reservation_extension_dates_invalid");
        return new(row.CheckOutDate, checkout);
    }

    private async Task ReleaseAsync(Reservation row, DateOnly start, string reason, DateTimeOffset now, CancellationToken token)
    {
        await availability.ReleaseNightsAsync(row, start, now, token);
        row.AvailabilityReleaseReason = reason.Trim();
    }

    private static DateOnly? ReleaseChoice(bool? release, DateOnly? day)
    {
        if (release is null || release != day.HasValue)
            throw new SecurityRequestException(400, "Choose whether to release nights and supply a date only when releasing them.",
                "reservation_release_choice_invalid");
        return day;
    }

    private void RecordDeparture(Reservation row, ReservationAction action, string code, DateTimeOffset actual,
        DateTimeOffset now, string? reason, string? warnings, DateOnly? releasedFrom = null, string? timestampReason = null)
    {
        row.ActualCheckOutAt = actual.UtcDateTime;
        row.Status = ReservationLifecycleRules.Next(row.Status, action);
        RecordTransition(row, ReservationStatus.CheckedIn, code, actual.UtcDateTime, now.UtcDateTime,
            reason, releasedFrom, warnings, timestampReason);
        audit.Record("reservation_" + code, "Reservation", row.Id);
    }

    private async Task<IReadOnlyList<string>> DepartureWarningsAsync(Reservation row, DateOnly departure, CancellationToken token)
    {
        var warnings = new List<string>();
        if (row.PaymentStatus != PaymentStatus.Paid) warnings.Add("payment_balance_unverified");
        if (departure > row.CheckOutDate)
        {
            warnings.Add("overdue_stay");
            if (await availability.ConflictAsync(row.PropertyId, new(row.CheckOutDate, departure.AddDays(1)), row.Id, null, token) is not null)
                warnings.Add("overstay_schedule_conflict");
        }
        return warnings;
    }

    private static DateTimeOffset DepartureTime(Reservation row, DateTimeOffset? requested, string? reason, DateTimeOffset now)
    {
        var actual = ActualTime(requested, reason, now);
        if (row.ActualCheckInAt is not { } arrival || row.ActualCheckOutAt is not null || actual.UtcDateTime < arrival)
            throw new SecurityRequestException(409, "Departure requires a recorded arrival and valid chronology.",
                "reservation_departure_chronology_invalid");
        return actual;
    }

    private static DateTimeOffset ActualTime(DateTimeOffset? requested, string? reason, DateTimeOffset now)
    {
        if (requested > now || requested is not null && string.IsNullOrWhiteSpace(reason))
            throw new SecurityRequestException(400, "Enter a past or current timestamp and justify manual entry.",
                "reservation_actual_time_invalid");
        return requested ?? now;
    }

    private static string? RequireWarnings(IReadOnlyList<string> required, IReadOnlyList<string>? accepted)
    {
        if (required.Any(warning => accepted?.Contains(warning, StringComparer.Ordinal) != true))
            throw new SecurityRequestException(409, "Acknowledge the required warnings.",
                "reservation_warning_acknowledgement_required") { Warnings = required };
        return required.Count == 0 ? null : string.Join(",", required);
    }

    private async Task ExecuteAsync(Guid id, byte[] version, ReservationAction action,
        Func<Reservation, Property, Task> apply, CancellationToken token)
    {
        access.EnsureBookingManager();
        var propertyId = await repository.Reservations.AsNoTracking().Where(row => row.Id == id)
            .Select(row => (Guid?)row.PropertyId).SingleOrDefaultAsync(token)
            ?? throw Missing();
        await transactions.ExecuteAsync([propertyId], async properties =>
        {
            var configurationLockRequired = action is ReservationAction.Confirm or ReservationAction.Extend or ReservationAction.Expire;
            if (configurationLockRequired)
                await locks.LockResourceAsync("property:" + propertyId, token);
            await locks.LockFinancialAsync(id, token);
            if (configurationLockRequired)
                await repository.Database.Entry(properties[propertyId]).ReloadAsync(token);
            await FinancialMutationGuard.EnsureClearAsync(repository.Database, id, token);
            var row = await repository.Reservations.SingleOrDefaultAsync(item => item.Id == id, token) ?? throw Missing();
            if (row.PropertyId != propertyId || version is not { Length: 8 } || !row.RowVersion.SequenceEqual(version))
                throw AvailabilityTransactions.Stale();
            var next = ReservationLifecycleRules.Next(row.Status, action);
            await apply(row, properties[propertyId]);
            if (row.Status != next) throw new InvalidOperationException("The lifecycle action did not apply its transition.");
            row.UpdatedAt = clock.GetUtcNow().UtcDateTime;
        }, token);
    }

    private async Task RefreshPaymentStatusAsync(Reservation row, decimal? entitlement, CancellationToken token)
    {
        var payments = await repository.Database.Set<ReservationPayment>()
            .Where(p => p.ReservationId == row.Id && !p.IsReversed).SumAsync(p => p.Amount, token);
        var refunds = await repository.Database.Set<ReservationRefund>()
            .Where(r => r.ReservationId == row.Id && !r.IsReversed).SumAsync(r => r.Amount, token);
        row.PaymentStatus = FinancialPaymentStatus.Derive(entitlement, payments, refunds);
    }

    private async Task<ReservationPriceRevision> ValidateAcceptedPricesAsync(Reservation row, CancellationToken token)
    {
        var accepted = await repository.Revisions.AsNoTracking().Where(revision => revision.ReservationId == row.Id)
            .OrderByDescending(revision => revision.Number).Include(revision => revision.Nights).FirstOrDefaultAsync(token);
        if (accepted is null || accepted.CheckInDate != row.CheckInDate || accepted.CheckOutDate != row.CheckOutDate ||
            accepted.Mode != row.RevenueInputMode || accepted.GrossAmount != row.GrossAmount ||
            accepted.PlatformFees != row.PlatformFees || accepted.NetAmount != row.NetPlatformRevenue ||
            accepted.Nights.Count != row.CheckOutDate.DayNumber - row.CheckInDate.DayNumber ||
            accepted.Nights.Any(night => night.Night < row.CheckInDate || night.Night >= row.CheckOutDate) ||
            accepted.Nights.Sum(night => night.Amount) != (accepted.GrossAmount ?? accepted.NetAmount))
            throw new SecurityRequestException(409, "A matching accepted nightly price revision is required.",
                "reservation_lifecycle_prices_required");
        return accepted;
    }

    private void RecordTransition(Reservation row, ReservationStatus previous, string action, DateTime effectiveAt,
        DateTime recordedAt, string? reason = null, DateOnly? releasedFrom = null, string? warnings = null,
        string? timestampReason = null)
        => repository.Database.Add(new ReservationStatusHistory { OrganizationId = row.OrganizationId, ReservationId = row.Id,
            ActorId = access.Actor, OldStatus = previous, NewStatus = row.Status, ActionCode = action, EffectiveAt = effectiveAt,
            ChangedAt = recordedAt, Reason = reason, ReleasedFrom = releasedFrom, AcknowledgedWarnings = warnings,
            TimestampReason = timestampReason });

    private static SecurityRequestException Missing() => new(404, "Reservation not found.", "reservation_not_found");

    private async Task<Reservation> FindAsync(Guid id, CancellationToken token)
    {
        access.EnsureBookingManager();
        return await repository.Reservations.AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, token) ?? throw Missing();
    }
}
