using System.Buffers.Binary;
using HostGrid.Api.Entities.Organization;

namespace HostGrid.Api.Entities.Finance;

internal enum FinancialOperationKind : byte
{
    RecordPayment = 1,
    RecordRefund = 2,
    CancelReservation = 3,
    CorrectPayment = 4,
    ReversePayment = 5
}

internal enum FinancialOperationState : byte
{
    Prepared = 1,
    Succeeded = 2,
    DefinitivelyRejected = 3,
    AbandonedBeforeExecution = 4
}

internal readonly record struct CancellationOperationBasis(DateOnly CheckIn, DateOnly CheckOut, DateOnly BusinessDate)
{
    internal byte[] Encode()
    {
        if (CheckIn >= CheckOut)
            throw new ArgumentException("Cancellation basis must contain an ordered stay.");
        var value = new byte[12];
        BinaryPrimitives.WriteInt32BigEndian(value, CheckIn.DayNumber);
        BinaryPrimitives.WriteInt32BigEndian(value.AsSpan(4), CheckOut.DayNumber);
        BinaryPrimitives.WriteInt32BigEndian(value.AsSpan(8), BusinessDate.DayNumber);
        return value;
    }

    internal static CancellationOperationBasis Decode(ReadOnlySpan<byte> value) => new(
        DateOnly.FromDayNumber(BinaryPrimitives.ReadInt32BigEndian(value)),
        DateOnly.FromDayNumber(BinaryPrimitives.ReadInt32BigEndian(value[4..])),
        DateOnly.FromDayNumber(BinaryPrimitives.ReadInt32BigEndian(value[8..])));
}

internal abstract record FinancialOperationResult;
internal sealed record PaymentOperationResult(Guid PaymentId) : FinancialOperationResult;
internal sealed record RefundOperationResult(Guid RefundId) : FinancialOperationResult;
internal sealed record CancellationOperationResult(Guid CancellationId) : FinancialOperationResult;
internal sealed record CorrectionOperationResult(Guid OriginalPaymentId, Guid ReplacementPaymentId) : FinancialOperationResult;
internal sealed record ReversalOperationResult(Guid OriginalPaymentId) : FinancialOperationResult;

internal sealed class FinancialOperation : ITenantEntity
{
    private FinancialOperation() { }

    public Guid Id { get; private set; }
    public long CreationOrder { get; private set; }
    public Guid OrganizationId { get; set; }
    public Guid ReservationId { get; private set; }
    public Guid ClientRequestId { get; private set; }
    public FinancialOperationKind Kind { get; private set; }
    public FinancialOperationState State { get; private set; }
    public Guid InitiatedBy { get; private set; }
    public Guid? ResolvedBy { get; private set; }
    public byte[] Fingerprint { get; private set; } = [];
    public short FingerprintVersion { get; private set; }
    public string? PreparedIntent { get; private set; }
    public byte[]? CancellationBasis { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime? CompletedAt { get; private set; }
    public Guid? OriginalPaymentId { get; private set; }
    public Guid? ResultPaymentId { get; private set; }
    public Guid? ResultRefundId { get; private set; }
    public Guid? ResultCancellationId { get; private set; }
    public string? ResultCode { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    internal static FinancialOperation Prepare(Guid id, Guid organizationId, Guid reservationId, Guid clientRequestId,
        Guid initiator, FinancialOperationKind kind, ReadOnlySpan<byte> fingerprint, short fingerprintVersion,
        FinancialOperationIntent intent, DateTime createdAt, CancellationOperationBasis? cancellationBasis = null)
    {
        if (id == Guid.Empty || organizationId == Guid.Empty || reservationId == Guid.Empty
            || clientRequestId == Guid.Empty || initiator == Guid.Empty)
            throw new ArgumentException("Financial operation identifiers must be nonempty.");
        if (fingerprint.Length != 32 || fingerprintVersion <= 0)
            throw new ArgumentException("A versioned SHA-256 fingerprint is required.", nameof(fingerprint));
        if ((kind == FinancialOperationKind.CancelReservation) != cancellationBasis.HasValue)
            throw new ArgumentException("Only cancellation requires a cancellation basis.", nameof(cancellationBasis));
        RequireUtc(createdAt);

        return new FinancialOperation
        {
            Id = id, OrganizationId = organizationId, ReservationId = reservationId, ClientRequestId = clientRequestId,
            InitiatedBy = initiator, Kind = kind, State = FinancialOperationState.Prepared, Fingerprint = fingerprint.ToArray(),
            FingerprintVersion = fingerprintVersion, PreparedIntent = FinancialOperationIntentCodec.Serialize(kind, intent),
            CancellationBasis = cancellationBasis?.Encode(), CreatedAt = createdAt
        };
    }

    internal FinancialOperationIntent ReadIntent() => FinancialOperationIntentCodec.Deserialize(Kind,
        PreparedIntent ?? throw new InvalidOperationException("Only a prepared operation retains its intent."));

    internal void Succeed(Guid actor, DateTime completedAt, FinancialOperationResult result)
    {
        ValidateResolution(actor, completedAt);
        if (actor != InitiatedBy)
            throw new InvalidOperationException("Only the initiating actor can execute the prepared intent.");

        switch (Kind, result)
        {
            case (FinancialOperationKind.RecordPayment, PaymentOperationResult payment) when payment.PaymentId != Guid.Empty:
                ResultPaymentId = payment.PaymentId;
                ResultCode = "payment_recorded";
                break;
            case (FinancialOperationKind.RecordRefund, RefundOperationResult refund) when refund.RefundId != Guid.Empty:
                ResultRefundId = refund.RefundId;
                ResultCode = "refund_recorded";
                break;
            case (FinancialOperationKind.CancelReservation, CancellationOperationResult cancellation) when cancellation.CancellationId != Guid.Empty:
                ResultCancellationId = cancellation.CancellationId;
                ResultCode = "reservation_cancelled";
                break;
            case (FinancialOperationKind.CorrectPayment, CorrectionOperationResult correction)
                when ReadIntent() is CorrectionOperationIntent intent && intent.PaymentId == correction.OriginalPaymentId
                    && correction.ReplacementPaymentId != Guid.Empty && correction.ReplacementPaymentId != correction.OriginalPaymentId:
                OriginalPaymentId = correction.OriginalPaymentId;
                ResultPaymentId = correction.ReplacementPaymentId;
                ResultCode = "payment_corrected";
                break;
            case (FinancialOperationKind.ReversePayment, ReversalOperationResult reversal)
                when ReadIntent() is ReversalOperationIntent intent && intent.PaymentId == reversal.OriginalPaymentId:
                OriginalPaymentId = reversal.OriginalPaymentId;
                ResultCode = "payment_reversed";
                break;
            default:
                throw new ArgumentException("The result does not match the prepared operation.", nameof(result));
        }

        Complete(FinancialOperationState.Succeeded, actor, completedAt);
    }

    internal void Reject(Guid actor, DateTime completedAt, string rejectionCode)
    {
        ValidateResolution(actor, completedAt);
        if (actor != InitiatedBy)
            throw new InvalidOperationException("Only the initiating actor can execute the prepared intent.");
        if (rejectionCode.Length is < 1 or > 80 || !rejectionCode.All(character => character is >= 'a' and <= 'z'
            or >= '0' and <= '9' or '_'))
            throw new ArgumentException("A stable rejection code is required.", nameof(rejectionCode));
        ResultCode = rejectionCode;
        Complete(FinancialOperationState.DefinitivelyRejected, actor, completedAt);
    }

    // The caller must prove abandonment under the reservation lock before using this transition.
    internal void MarkAbandoned(Guid actor, DateTime completedAt)
    {
        ValidateResolution(actor, completedAt);
        ResultCode = "financial_operation_abandoned";
        Complete(FinancialOperationState.AbandonedBeforeExecution, actor, completedAt);
    }

    private void ValidateResolution(Guid actor, DateTime completedAt)
    {
        if (State != FinancialOperationState.Prepared)
            throw new InvalidOperationException("A terminal financial operation cannot change state.");
        RequireUtc(completedAt);
        if (actor == Guid.Empty || completedAt < CreatedAt)
            throw new ArgumentException("Financial resolution requires an actor and an ordered completion time.");
    }

    private void Complete(FinancialOperationState state, Guid actor, DateTime completedAt)
    {
        State = state;
        ResolvedBy = actor;
        CompletedAt = completedAt;
        PreparedIntent = null;
    }

    private static void RequireUtc(DateTime value)
    {
        if (value.Kind != DateTimeKind.Utc)
            throw new ArgumentException("Financial operation timestamps must be UTC.", nameof(value));
    }
}
