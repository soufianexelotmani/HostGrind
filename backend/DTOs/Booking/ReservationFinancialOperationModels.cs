using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using HostGrid.Api.Enums;

namespace HostGrid.Api.DTOs.Booking;

/// <summary>
/// Public durable financial operation kind contract. The values mirror the internal registry kinds.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum FinancialOperationKind : byte
{
    RecordPayment = 1,
    RecordRefund = 2,
    CancelReservation = 3,
    CorrectPayment = 4,
    ReversePayment = 5
}

/// <summary>
/// Public durable financial operation state contract. The values mirror the internal registry states.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum FinancialOperationState : byte
{
    Prepared = 1,
    Succeeded = 2,
    DefinitivelyRejected = 3,
    AbandonedBeforeExecution = 4
}

/// <summary>
/// Opaque server-observed financial context token binding tenant, reservation and ledger versions.
/// The token is an equality precondition and grants no authority.
/// </summary>
public sealed record FinancialOperationContext(
    string ReservationVersion, string? LatestOperationVersion, string? LatestPaymentVersion, string? LatestRefundVersion);

/// <summary>
/// Preparation request for a durable financial operation. The kind discriminator selects the intent shape.
/// No tenant or actor is accepted in the body; scope is bound by the route and server-side authorization.
/// </summary>
public sealed record FinancialOperationPrepareRequest(
    Guid ClientRequestId, FinancialOperationContext ObservedContext, FinancialOperationKind Kind,
    FinancialOperationIntentRequest Intent);

[JsonConverter(typeof(FinancialOperationIntentRequestConverter))]
public abstract record FinancialOperationIntentRequest;

public sealed record PaymentOperationIntentRequest(decimal Amount, string Currency, DateOnly PaidOn, PaymentMethod Method,
    SettlementParty Receiver, string? Reference, string? Notes, Guid? EvidenceFileId, PaymentIntent? Intent)
    : FinancialOperationIntentRequest;

public sealed record RefundOperationIntentRequest(decimal Amount, string Currency, DateOnly RefundedOn, PaymentMethod Method,
    SettlementParty Payer, string Reason, string? Reference, Guid? EvidenceFileId, Guid? PaymentId)
    : FinancialOperationIntentRequest;

public sealed record CancellationOperationIntentRequest(byte[] Version, CancellationInitiator Initiator, string Reason,
    decimal RetainedFee, decimal? ActualPlatformFees, bool ReleaseRemainingNights, DateOnly? ReleaseDate,
    IReadOnlyList<string>? AcknowledgedWarnings) : FinancialOperationIntentRequest;

public sealed record CorrectionOperationIntentRequest(Guid PaymentId, CorrectionReplacementRequest Replacement, string Reason)
    : FinancialOperationIntentRequest;

public sealed record ReversalOperationIntentRequest(Guid PaymentId, string Reason) : FinancialOperationIntentRequest;

public sealed record CorrectionReplacementRequest(decimal Amount, string Currency, DateOnly PaidOn, PaymentMethod Method,
    SettlementParty Receiver, string? Reference, Guid? EvidenceFileId, PaymentIntent? Intent)
{
}

/// <summary>
/// Typed durable outcome references. The result is null unless the operation succeeded.
/// </summary>
public sealed record FinancialOperationResult
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public Guid? PaymentId { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public Guid? RefundId { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public Guid? CancellationId { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public Guid? OriginalPaymentId { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public Guid? ReplacementPaymentId { get; init; }
}

/// <summary>
/// Authoritative durable operation status and receipt. The intent is exposed only while Prepared and for
/// the initiating authorized Manager.
/// </summary>
public sealed record FinancialOperationStatusResponse(
    Guid OperationId, FinancialOperationKind Kind, FinancialOperationState State, DateTime CreatedAt, DateTime? CompletedAt,
    string? ResultCode, FinancialOperationResult? Result, FinancialOperationIntentRequest? Intent);

/// <summary>
/// Reservation-scoped durable operation discovery. The active entry is always included; recent entries are
/// terminal records in descending completion order within the discovery window.
/// </summary>
public sealed record FinancialOperationDiscoveryResponse(
    IReadOnlyList<FinancialOperationStatusResponse> Active, IReadOnlyList<FinancialOperationStatusResponse> Recent,
    string? NextCursor, FinancialOperationContext ObservedContext);

/// <summary>
/// Kind-dispatched JSON converter for the typed financial intent contract.
/// </summary>
public sealed class FinancialOperationIntentRequestConverter : JsonConverter<FinancialOperationIntentRequest>
{
    public override FinancialOperationIntentRequest? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        using var document = JsonSerializer.Deserialize<JsonDocument>(ref reader, options) ?? throw new JsonException("The financial intent document is required.");
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object) throw new JsonException("The financial intent must be a JSON object.");
        var kind = root.TryGetProperty("kind", out var kindElement) && kindElement.ValueKind == JsonValueKind.String ? kindElement.GetString() : null;
        if (string.IsNullOrEmpty(kind)) throw new JsonException("The financial intent kind is required.");
        var payload = root.Clone();
        return kind switch
        {
            "RecordPayment" => JsonSerializer.Deserialize<PaymentOperationIntentRequest>(payload.GetRawText(), options),
            "RecordRefund" => JsonSerializer.Deserialize<RefundOperationIntentRequest>(payload.GetRawText(), options),
            "CancelReservation" => JsonSerializer.Deserialize<CancellationOperationIntentRequest>(payload.GetRawText(), options),
            "CorrectPayment" => JsonSerializer.Deserialize<CorrectionOperationIntentRequest>(payload.GetRawText(), options),
            "ReversePayment" => JsonSerializer.Deserialize<ReversalOperationIntentRequest>(payload.GetRawText(), options),
            _ => throw new JsonException("Unsupported financial operation kind.")
        };
    }

    public override void Write(Utf8JsonWriter writer, FinancialOperationIntentRequest value, JsonSerializerOptions options)
    {
        var kind = value switch
        {
            PaymentOperationIntentRequest payment => "RecordPayment",
            RefundOperationIntentRequest refund => "RecordRefund",
            CancellationOperationIntentRequest cancellation => "CancelReservation",
            CorrectionOperationIntentRequest correction => "CorrectPayment",
            ReversalOperationIntentRequest reversal => "ReversePayment",
            _ => null
        };
        if (kind is null) throw new JsonException("Unsupported financial operation kind.");
        using var document = JsonSerializer.SerializeToDocument(Concrete(value), options);
        writer.WriteStartObject();
        writer.WritePropertyName("kind");
        writer.WriteStringValue(kind);
        foreach (var property in document.RootElement.EnumerateObject())
        {
            writer.WritePropertyName(property.Name);
            writer.WriteRawValue(Encoding.UTF8.GetBytes(property.Value.GetRawText()), skipInputValidation: true);
        }
        writer.WriteEndObject();
    }

    public override bool CanConvert(Type typeToConvert) => typeToConvert == typeof(FinancialOperationIntentRequest);

    private static object Concrete(FinancialOperationIntentRequest value) => value switch
    {
        PaymentOperationIntentRequest payment => payment,
        RefundOperationIntentRequest refund => refund,
        CancellationOperationIntentRequest cancellation => cancellation,
        CorrectionOperationIntentRequest correction => correction,
        ReversalOperationIntentRequest reversal => reversal,
        _ => throw new InvalidOperationException("Unsupported financial operation intent.")
    };
}
