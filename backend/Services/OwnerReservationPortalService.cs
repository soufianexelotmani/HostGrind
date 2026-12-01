using HostGrid.Api.DTOs.Booking;
using HostGrid.Api.DTOs.Properties;
using HostGrid.Api.Entities.Booking;
using HostGrid.Api.Entities.Property;
using HostGrid.Api.Enums;
using HostGrid.Api.Repositories;
using HostGrid.Api.Security;
using Microsoft.EntityFrameworkCore;

namespace HostGrid.Api.Services;

/// <summary>
/// Read-only, Owner-scoped reservation portal projection. Reuses authoritative reservation,
/// payment, refund and cancellation services; introduces no financial calculations or mutations.
/// </summary>
public sealed class OwnerReservationPortalService(
    ReservationRepository reservations,
    PortfolioRepository portfolio,
    PortfolioAccess access,
    PaymentManagement payments,
    RefundManagement refunds,
    TimeProvider clock)
{
    private const string Currency = "MAD";

    internal async Task<Page<OwnerReservationSummary>> ListAsync(OwnerReservationFilter filter, CancellationToken token)
    {
        EnsureOwner();
        var page = Math.Clamp(filter.Page, 1, 100000);
        var size = Math.Clamp(filter.Size, 1, 100);
        var propertyIds = await access.VisibleProperties().Select(row => row.Id).ToListAsync(token);
        if (filter.Property is Guid requested)
        {
            // Client-supplied property filters can only narrow the server-authorized scope.
            propertyIds = propertyIds.Where(id => id == requested).ToList();
        }
        if (propertyIds.Count == 0) return new([], 0, page, size);

        var authorized = propertyIds.ToArray();
        var query = reservations.Reservations.AsNoTracking()
            .Where(row => authorized.Contains(row.PropertyId))
            .Join(portfolio.Properties.AsNoTracking(), row => row.PropertyId, property => property.Id,
                (row, property) => new { Row = row, PropertyName = property.Name })
            .Where(pair => pair.Row.OrganizationId == access.OrganizationId)
            .AsQueryable();

        if (filter.Source is { } source) query = query.Where(pair => pair.Row.Source == source);
        if (filter.Status is { } status) query = query.Where(pair => pair.Row.Status == status);
        if (filter.PaymentStatus is { } paymentStatus) query = query.Where(pair => pair.Row.PaymentStatus == paymentStatus);
        if (filter.ArrivalFrom is { } arrivalFrom) query = query.Where(pair => pair.Row.CheckInDate >= arrivalFrom);
        if (filter.ArrivalTo is { } arrivalTo) query = query.Where(pair => pair.Row.CheckInDate <= arrivalTo);
        if (filter.DepartureFrom is { } departureFrom) query = query.Where(pair => pair.Row.CheckOutDate >= departureFrom);
        if (filter.DepartureTo is { } departureTo) query = query.Where(pair => pair.Row.CheckOutDate <= departureTo);
        if (!string.IsNullOrWhiteSpace(filter.Reference))
        {
            var term = filter.Reference.Trim();
            query = query.Where(pair => pair.Row.Reference.Contains(term));
        }

        var projected = query.Select(pair => new OwnerReservationSummary(
            pair.Row.Id, pair.Row.Reference, pair.Row.PropertyId, pair.PropertyName, pair.Row.Source,
            pair.Row.CheckInDate, pair.Row.CheckOutDate, pair.Row.Status, pair.Row.PaymentStatus, pair.Row.NetPlatformRevenue));

        var ordered = filter.Sort switch
        {
            "arrival" => projected.OrderBy(row => row.CheckInDate),
            "departure" => projected.OrderBy(row => row.CheckOutDate),
            "-departure" => projected.OrderByDescending(row => row.CheckOutDate),
            "reference" => projected.OrderBy(row => row.Reference),
            "-reference" => projected.OrderByDescending(row => row.Reference),
            _ => projected.OrderByDescending(row => row.CheckInDate)
        };
        return await PortfolioRepository.PageAsync(ordered.ThenBy(row => row.Id), page, size, token);
    }

    internal async Task<OwnerReservationDetail> GetAsync(Guid id, CancellationToken token)
    {
        EnsureOwner();
        var reservation = await reservations.Reservations.AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, token) ?? throw Missing();
        await access.PropertyAsync(reservation.PropertyId, false, token, tracking: false);
        var property = await portfolio.Properties.AsNoTracking().SingleOrDefaultAsync(row => row.Id == reservation.PropertyId, token)
            ?? throw Missing();
        var financial = await payments.SummaryAsync(id, token);
        var cancellation = await FindCancellationAsync(id, token);
        return new OwnerReservationDetail(
            new OwnerReservationSummary(reservation.Id, reservation.Reference, reservation.PropertyId, property.Name,
                reservation.Source, reservation.CheckInDate, reservation.CheckOutDate, reservation.Status,
                reservation.PaymentStatus, reservation.NetPlatformRevenue),
            new OwnerPropertyView(property.Id, property.Reference, property.Name, property.Address, property.City, property.Status),
            reservation.Adults, reservation.Children, reservation.CheckOutDate.DayNumber - reservation.CheckInDate.DayNumber, Currency,
            reservation.GrossAmount, reservation.PlatformFees, reservation.NetPlatformRevenue, reservation.CommissionRateSnapshot,
            reservation.CommissionAmount, reservation.ConfirmationDate, reservation.ActualCheckInAt, reservation.ActualCheckOutAt,
            reservation.AvailabilityReleasedFrom, financial, cancellation);
    }

    internal async Task<FinancialSummaryView> FinancialSummaryAsync(Guid id, CancellationToken token)
    {
        EnsureOwner();
        await EnsureScopedReservationAsync(id, token);
        return await payments.SummaryAsync(id, token);
    }

    internal async Task<Page<OwnerPaymentView>> PaymentsAsync(Guid id, int page, int size, CancellationToken token)
    {
        EnsureOwner();
        await EnsureScopedReservationAsync(id, token);
        var safePage = Math.Clamp(page, 1, 100000);
        var safeSize = Math.Clamp(size, 1, 100);
        var items = await payments.ListAsync(id, safePage, safeSize, token);
        var total = await reservations.Database.Set<ReservationPayment>().AsNoTracking()
            .CountAsync(payment => payment.ReservationId == id, token);
        return new(items.Select(ToPayment).ToArray(), total, safePage, safeSize);
    }

    internal async Task<Page<OwnerRefundView>> RefundsAsync(Guid id, int page, int size, CancellationToken token)
    {
        EnsureOwner();
        await EnsureScopedReservationAsync(id, token);
        var safePage = Math.Clamp(page, 1, 100000);
        var safeSize = Math.Clamp(size, 1, 100);
        var items = await refunds.ListAsync(id, safePage, safeSize, token);
        var total = await reservations.Database.Set<ReservationRefund>().AsNoTracking()
            .CountAsync(refund => refund.ReservationId == id, token);
        return new(items.Select(ToRefund).ToArray(), total, safePage, safeSize);
    }

    internal async Task<OwnerCancellationView?> CancellationAsync(Guid id, CancellationToken token)
    {
        EnsureOwner();
        await EnsureScopedReservationAsync(id, token);
        return await FindCancellationAsync(id, token);
    }

    internal async Task<OwnerLifecycleView> LifecycleAsync(Guid id, CancellationToken token)
    {
        EnsureOwner();
        var reservation = await EnsureScopedReservationAsync(id, token);
        var releasedAt = reservation.AvailabilityReleasedAt;
        return new OwnerLifecycleView(reservation.Status, PropertyAvailability.BusinessDate(clock.GetUtcNow()),
            reservation.ConfirmationDate, reservation.ConfirmedAt, Utc(reservation.ActualCheckInAt), Utc(reservation.ActualCheckOutAt),
            reservation.AvailabilityReleasedFrom, releasedAt is DateTime time ? new DateTimeOffset(time, TimeSpan.Zero) : null);
    }

    internal async Task<Page<OwnerLifecycleEvent>> LifecycleHistoryAsync(Guid id, int page, int size, CancellationToken token)
    {
        EnsureOwner();
        await EnsureScopedReservationAsync(id, token);
        var safePage = Math.Clamp(page, 1, 100000);
        var safeSize = Math.Clamp(size, 1, 100);
        var source = reservations.Database.Set<ReservationStatusHistory>().AsNoTracking()
            .Where(row => row.ReservationId == id)
            .OrderByDescending(row => row.ChangedAt).ThenByDescending(row => row.Id)
            .Select(row => new OwnerLifecycleEvent(row.Id, row.ActionCode, row.OldStatus, row.NewStatus, row.ChangedAt,
                row.EffectiveAt, row.ReleasedFrom));
        return await PortfolioRepository.PageAsync(source, safePage, safeSize, token);
    }

    private static DateTimeOffset? Utc(DateTime? value) => value is DateTime time ? new DateTimeOffset(time, TimeSpan.Zero) : null;

    private async Task<Reservation> EnsureScopedReservationAsync(Guid id, CancellationToken token)
    {
        var reservation = await reservations.Reservations.AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, token) ?? throw Missing();
        await access.PropertyAsync(reservation.PropertyId, false, token, tracking: false);
        return reservation;
    }

    private async Task<OwnerCancellationView?> FindCancellationAsync(Guid reservationId, CancellationToken token)
    {
        var cancellation = await reservations.Database.Set<ReservationCancellation>().AsNoTracking()
            .SingleOrDefaultAsync(row => row.ReservationId == reservationId, token);
        return cancellation is null ? null : new OwnerCancellationView(cancellation.Id, cancellation.Initiator,
            cancellation.CancelledAt, cancellation.RecordedAt, cancellation.RetainedFee, cancellation.ActualPlatformFees,
            cancellation.NetCancellationRevenue, cancellation.CancellationCommission, cancellation.OutstandingBalance,
            cancellation.RefundPayable, cancellation.AvailabilityReleasedFrom);
    }

    private void EnsureOwner()
    {
        _ = access.OrganizationId;
        if (access.OwnerId is null)
            throw new SecurityRequestException(403, "The Owner reservation portal requires an Owner membership.", "owner_portal_forbidden");
    }

    private static OwnerPaymentView ToPayment(PaymentView payment) => new(payment.Id, payment.Amount, payment.Currency,
        payment.PaidOn, payment.RecordedAt, payment.Method, payment.Receiver, payment.IsReversed,
        payment.ReversesPaymentId, payment.ReplacedByPaymentId, payment.EvidenceFileId is not null);

    private static OwnerRefundView ToRefund(RefundView refund) => new(refund.Id, refund.Amount, refund.Currency,
        refund.RefundedOn, refund.RecordedAt, refund.Payer, refund.Method, refund.IsReversed,
        refund.ReversedByRefundId, refund.EvidenceFileId is not null);

    private static SecurityRequestException Missing() => new(404, "Reservation not found.", "reservation_not_found");
}
