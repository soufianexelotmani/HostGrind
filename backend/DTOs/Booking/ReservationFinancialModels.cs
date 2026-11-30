using System.Text.Json.Serialization;
using HostGrid.Api.Enums;

namespace HostGrid.Api.DTOs.Booking;

/// <summary>
/// Declares whether a PlatformPayout entry is a new guest receipt or a transfer of funds already received.
/// The value is validated at request time and is not persisted; historical entries remain compatible.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum PaymentIntent : short
{
    NewGuestReceipt = 0,
    ExistingFundsTransfer = 1
}

public sealed record PaymentWrite(decimal Amount, string Currency, DateOnly PaidOn, PaymentMethod Method,
    SettlementParty Receiver, string? Reference, string? Notes, Guid? EvidenceFileId = null, string? IdempotencyKey = null,
    PaymentIntent? Intent = null);

public sealed record PaymentReversalWrite(Guid PaymentId, string Reason);

public sealed record PaymentCorrectionWrite(Guid PaymentId, PaymentWrite Replacement, string Reason);

public sealed record PaymentView(Guid Id, decimal Amount, string Currency, DateOnly PaidOn, DateTime RecordedAt,
    Guid RecordedBy, PaymentMethod Method, SettlementParty Receiver, string? Reference, string? Notes,
    Guid? EvidenceFileId, bool IsReversed, Guid? ReversesPaymentId, Guid? ReplacedByPaymentId, byte[] RowVersion);

public sealed record RefundWrite(decimal Amount, string Currency, DateOnly RefundedOn, PaymentMethod Method,
    SettlementParty Payer, string Reason, string? Reference, Guid? EvidenceFileId, Guid? PaymentId, string? IdempotencyKey = null);

public sealed record RefundView(Guid Id, decimal Amount, string Currency, DateOnly RefundedOn, DateTime RecordedAt,
    Guid RecordedBy, SettlementParty Payer, PaymentMethod Method, string Reason, string? Reference,
    Guid? EvidenceFileId, bool IsReversed, Guid? ReversedByRefundId, byte[] RowVersion);

public sealed record CancellationWrite(byte[] Version, CancellationInitiator? Initiator, string Reason,
    decimal RetainedFee, decimal? ActualPlatformFees, bool ReleaseRemainingNights, DateOnly? ReleaseDate,
    IReadOnlyList<string>? AcknowledgedWarnings);

public sealed record CancellationView(Guid Id, CancellationInitiator Initiator, string Reason, DateTime CancelledAt,
    DateTime RecordedAt, Guid RecordedBy, decimal RetainedFee, decimal? ActualPlatformFees,
    decimal? NetCancellationRevenue, decimal? CancellationCommission, decimal? OutstandingBalance,
    decimal? RefundPayable, DateOnly? AvailabilityReleasedFrom);

public sealed record FinancialSummaryView(decimal? OriginalGrossAmount, decimal? OriginalPlatformFees,
    decimal? OriginalNetPlatformRevenue, decimal? CommissionRateSnapshot, decimal? CommissionAmount,
    decimal TotalPaymentsReceived, decimal TotalRefundsExecuted, decimal NetCashReceived,
    decimal? CurrentGuestAmountDue, decimal? OutstandingBalance, decimal? RefundPayable,
    PaymentStatus PaymentStatus, bool BalanceVerified, string? VerificationNote,
    decimal? OwnerShareBeforeCharges, decimal? CurrentNetPlatformRevenue, decimal? OriginalCommissionAmount);
