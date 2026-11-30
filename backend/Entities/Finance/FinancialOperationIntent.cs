using System.Text.Json;
using System.Text.Json.Serialization;
using HostGrid.Api.DTOs.Booking;
using HostGrid.Api.Enums;

namespace HostGrid.Api.Entities.Finance;

internal abstract record FinancialOperationIntent;

internal sealed record PaymentOperationIntent(decimal Amount, string Currency, DateOnly PaidOn, PaymentMethod Method,
    SettlementParty Receiver, string? Reference, string? Notes, Guid? EvidenceFileId, PaymentIntent? Intent)
    : FinancialOperationIntent;

internal sealed record RefundOperationIntent(decimal Amount, string Currency, DateOnly RefundedOn, PaymentMethod Method,
    SettlementParty Payer, string Reason, string? Reference, Guid? EvidenceFileId, Guid? PaymentId)
    : FinancialOperationIntent;

internal sealed record CancellationOperationIntent(byte[] Version, CancellationInitiator Initiator, string Reason,
    decimal RetainedFee, decimal? ActualPlatformFees, bool ReleaseRemainingNights, DateOnly? ReleaseDate,
    string[] AcknowledgedWarnings) : FinancialOperationIntent;

internal sealed record CorrectionReplacement(decimal Amount, string Currency, DateOnly PaidOn, PaymentMethod Method,
    SettlementParty Receiver, string? Reference, Guid? EvidenceFileId, PaymentIntent? Intent);

internal sealed record CorrectionOperationIntent(Guid PaymentId, CorrectionReplacement Replacement, string Reason)
    : FinancialOperationIntent;

internal sealed record ReversalOperationIntent(Guid PaymentId, string Reason) : FinancialOperationIntent;

internal static class FinancialOperationIntentCodec
{
    internal const int MaximumCharacters = 8192;
    private const string VersionPrefix = "v1";
    private static readonly JsonSerializerOptions Options = new()
    {
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false,
        MaxDepth = 8
    };

    internal static string Serialize(FinancialOperationKind kind, FinancialOperationIntent intent)
    {
        var type = IntentType(kind);
        if (intent.GetType() != type || !HasValidShape(intent))
            throw new ArgumentException("The prepared intent does not match the operation kind.", nameof(intent));

        var json = JsonSerializer.Serialize(intent, type, Options);
        var payload = "{\"" + VersionPrefix + "\":" + json + "}";
        ValidateLength(payload);
        return payload;
    }

    internal static FinancialOperationIntent Deserialize(FinancialOperationKind kind, string payload)
    {
        ValidateLength(payload);
        using var document = JsonDocument.Parse(payload, new JsonDocumentOptions { MaxDepth = Options.MaxDepth });
        if (document.RootElement.ValueKind != JsonValueKind.Object)
            throw new JsonException("Unsupported financial intent representation.");

        var properties = document.RootElement.EnumerateObject();
        if (!properties.MoveNext() || !properties.Current.NameEquals(VersionPrefix))
            throw new JsonException("Unsupported financial intent version.");

        var intent = properties.Current.Value.Deserialize(IntentType(kind), Options) as FinancialOperationIntent;
        if (properties.MoveNext() || intent is null || !HasValidShape(intent))
            throw new JsonException("Invalid financial intent shape.");
        return intent;
    }

    private static void ValidateLength(string value)
    {
        if (value.Length > MaximumCharacters)
            throw new ArgumentException("The prepared intent exceeds the persistence limit.", nameof(value));
    }

    private static Type IntentType(FinancialOperationKind kind) => kind switch
    {
        FinancialOperationKind.RecordPayment => typeof(PaymentOperationIntent),
        FinancialOperationKind.RecordRefund => typeof(RefundOperationIntent),
        FinancialOperationKind.CancelReservation => typeof(CancellationOperationIntent),
        FinancialOperationKind.CorrectPayment => typeof(CorrectionOperationIntent),
        FinancialOperationKind.ReversePayment => typeof(ReversalOperationIntent),
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };

    private static bool HasValidShape(FinancialOperationIntent intent) => intent switch
    {
        PaymentOperationIntent payment => ValidPaymentFields(payment.Currency, payment.Method, payment.Receiver, payment.Intent),
        RefundOperationIntent refund => ValidPaymentFields(refund.Currency, refund.Method, refund.Payer, null)
            && refund.Reason is not null,
        CancellationOperationIntent cancellation => cancellation.Version is { Length: 8 }
            && Enum.IsDefined(cancellation.Initiator) && cancellation.Reason is not null
            && cancellation.AcknowledgedWarnings is not null && cancellation.AcknowledgedWarnings.All(warning => warning is not null),
        CorrectionOperationIntent correction => correction.PaymentId != Guid.Empty && correction.Reason is not null
            && correction.Replacement is { } replacement
            && ValidPaymentFields(replacement.Currency, replacement.Method, replacement.Receiver, replacement.Intent),
        ReversalOperationIntent reversal => reversal.PaymentId != Guid.Empty && reversal.Reason is not null,
        _ => false
    };

    private static bool ValidPaymentFields(string currency, PaymentMethod method, SettlementParty party, PaymentIntent? intent)
        => currency is not null && Enum.IsDefined(method) && Enum.IsDefined(party)
            && (intent is null || Enum.IsDefined(intent.Value));
}
