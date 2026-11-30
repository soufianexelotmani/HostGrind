using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using HostGrid.Api.DTOs.Booking;
using HostGrid.Api.Entities.Finance;
using FinancialOperationKindInternal = HostGrid.Api.Entities.Finance.FinancialOperationKind;

namespace HostGrid.Api.Services;

internal static class FinancialRequestFingerprint
{
    internal const short Version = 1;

    internal static FinancialOperationIntent Normalize(FinancialOperationIntent intent) => intent switch
    {
        PaymentOperationIntent payment => payment with
        {
            Amount = Number(payment.Amount), Reference = FinancialIdempotency.NormalizeText(payment.Reference),
            Notes = FinancialIdempotency.NormalizeText(payment.Notes)
        },
        RefundOperationIntent refund => refund with
        {
            Amount = Number(refund.Amount), Reference = FinancialIdempotency.NormalizeText(refund.Reference),
            Reason = refund.Reason.Trim()
        },
        CancellationOperationIntent cancellation => cancellation with
        {
            RetainedFee = Number(cancellation.RetainedFee),
            ActualPlatformFees = cancellation.ActualPlatformFees is { } fees ? Number(fees) : null,
            Reason = cancellation.Reason.Trim(),
            ReleaseDate = cancellation.ReleaseRemainingNights ? cancellation.ReleaseDate : null,
            AcknowledgedWarnings = CancellationManagement.NormalizeWarnings(cancellation.AcknowledgedWarnings)
        },
        CorrectionOperationIntent correction => correction with
        {
            Reason = correction.Reason.Trim(),
            Replacement = correction.Replacement with
            {
                Amount = Number(correction.Replacement.Amount),
                Reference = FinancialIdempotency.NormalizeText(correction.Replacement.Reference)
            }
        },
        ReversalOperationIntent reversal => reversal with { Reason = reversal.Reason.Trim() },
        _ => throw new ArgumentOutOfRangeException(nameof(intent))
    };

    internal static byte[] Compute(FinancialOperationKindInternal kind, FinancialOperationIntent normalized,
        CancellationOperationBasis? basis)
    {
        if (normalized is CancellationOperationIntent cancellation && basis is { } original)
        {
            normalized = cancellation with
            {
                Version = new byte[8],
                ReleaseDate = EffectiveReleaseDate(cancellation, original)
            };
        }
        var canonical = FinancialOperationIntentCodec.Serialize(kind, normalized);
        return SHA256.HashData(Encoding.UTF8.GetBytes(((byte)kind).ToString(CultureInfo.InvariantCulture) + ":" + canonical));
    }

    internal static DateOnly? EffectiveReleaseDate(CancellationOperationIntent intent, CancellationOperationBasis basis)
        => CancellationManagement.EffectiveReleaseDate(basis.CheckIn, basis.CheckOut, intent.ReleaseRemainingNights,
            intent.ReleaseDate, basis.BusinessDate);

    internal static PaymentWrite ToWrite(PaymentOperationIntent payment) => new(payment.Amount, payment.Currency,
        payment.PaidOn, payment.Method, payment.Receiver, payment.Reference, payment.Notes, payment.EvidenceFileId, Intent: payment.Intent);

    internal static PaymentWrite ToWrite(CorrectionReplacement payment) => new(payment.Amount, payment.Currency,
        payment.PaidOn, payment.Method, payment.Receiver, payment.Reference, null, payment.EvidenceFileId, Intent: payment.Intent);

    internal static RefundWrite ToWrite(RefundOperationIntent refund) => new(refund.Amount, refund.Currency, refund.RefundedOn,
        refund.Method, refund.Payer, refund.Reason, refund.Reference, refund.EvidenceFileId, refund.PaymentId);

    internal static CancellationWrite ToWrite(CancellationOperationIntent cancellation) => new(cancellation.Version,
        cancellation.Initiator, cancellation.Reason, cancellation.RetainedFee, cancellation.ActualPlatformFees,
        cancellation.ReleaseRemainingNights, cancellation.ReleaseDate, cancellation.AcknowledgedWarnings);

    private static decimal Number(decimal value)
        => decimal.Parse(value.ToString("G29", CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture);
}
