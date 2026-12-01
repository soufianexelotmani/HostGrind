using HostGrid.Api.DTOs.Properties;
using HostGrid.Api.Enums;

namespace HostGrid.Api.DTOs.Booking;

/// <summary>Owner-scoped reservation listing filter. No Owner or tenant identifier is accepted as authority.</summary>
public sealed record OwnerReservationFilter(
    Guid? Property = null,
    BookingSource? Source = null,
    ReservationStatus? Status = null,
    PaymentStatus? PaymentStatus = null,
    DateOnly? ArrivalFrom = null,
    DateOnly? ArrivalTo = null,
    DateOnly? DepartureFrom = null,
    DateOnly? DepartureTo = null,
    string? Reference = null,
    string? Sort = null,
    int Page = 1,
    int Size = 20);

/// <summary>Minimal Owner projection of a reservation. No guest contact, Manager notes or operational intent.</summary>
public sealed record OwnerReservationSummary(
    Guid Id,
    string Reference,
    Guid PropertyId,
    string PropertyName,
    BookingSource Source,
    DateOnly CheckInDate,
    DateOnly CheckOutDate,
    ReservationStatus Status,
    PaymentStatus PaymentStatus,
    decimal NetAmount);

public sealed record OwnerPropertyView(
    Guid Id,
    string Reference,
    string Name,
    string Address,
    string City,
    PropertyStatus Status);

public sealed record OwnerCancellationView(
    Guid Id,
    CancellationInitiator Initiator,
    DateTime CancelledAt,
    DateTime RecordedAt,
    decimal RetainedFee,
    decimal? ActualPlatformFees,
    decimal? NetCancellationRevenue,
    decimal? CancellationCommission,
    decimal? OutstandingBalance,
    decimal? RefundPayable,
    DateOnly? AvailabilityReleasedFrom);

/// <summary>Read-only Owner reservation detail. Reuses authoritative FinancialSummaryView; no duplicate calculation.</summary>
public sealed record OwnerReservationDetail(
    OwnerReservationSummary Summary,
    OwnerPropertyView Property,
    short Adults,
    short Children,
    int NightCount,
    string Currency,
    decimal? OriginalGrossAmount,
    decimal? OriginalPlatformFees,
    decimal? OriginalNetPlatformRevenue,
    decimal? CommissionRateSnapshot,
    decimal? OriginalCommissionAmount,
    DateOnly? ConfirmationDate,
    DateTime? ActualCheckInAt,
    DateTime? ActualCheckOutAt,
    DateOnly? AvailabilityReleasedFrom,
    FinancialSummaryView Financial,
    OwnerCancellationView? Cancellation);

public sealed record OwnerPaymentView(
    Guid Id,
    decimal Amount,
    string Currency,
    DateOnly PaidOn,
    DateTime RecordedAt,
    PaymentMethod Method,
    SettlementParty Receiver,
    bool IsReversed,
    Guid? ReversesPaymentId,
    Guid? ReplacedByPaymentId,
    bool HasEvidence);

public sealed record OwnerRefundView(
    Guid Id,
    decimal Amount,
    string Currency,
    DateOnly RefundedOn,
    DateTime RecordedAt,
    SettlementParty Payer,
    PaymentMethod Method,
    bool IsReversed,
    Guid? ReversedByRefundId,
    bool HasEvidence);

/// <summary>Minimal read-only Owner lifecycle. No Manager available actions, warnings, notes or actor identifiers.</summary>
public sealed record OwnerLifecycleView(
    ReservationStatus Status,
    DateOnly BusinessDate,
    DateOnly? ConfirmationDate,
    DateTime? ConfirmedAt,
    DateTimeOffset? ActualCheckInAt,
    DateTimeOffset? ActualCheckOutAt,
    DateOnly? AvailabilityReleasedFrom,
    DateTimeOffset? AvailabilityReleasedAt);

/// <summary>Minimal read-only Owner lifecycle history event. No actorId, reasons, warnings or timestamp notes.</summary>
public sealed record OwnerLifecycleEvent(
    Guid Id,
    string? Action,
    ReservationStatus PreviousStatus,
    ReservationStatus Status,
    DateTime RecordedAt,
    DateTime? EffectiveAt,
    DateOnly? ReleasedFrom);
