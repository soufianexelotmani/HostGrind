using System.Text.Json;
using HostGrid.Api.Entities.Finance;
using HostGrid.Api.Enums;

namespace HostGrid.Persistence.Tests;

public sealed class FinancialOperationIntentTests
{
    private const FinancialOperationKind Kind = FinancialOperationKind.RecordPayment;
    private static readonly PaymentOperationIntent Payment = new(12.34m, "MAD", new DateOnly(2026, 11, 30),
        PaymentMethod.Cash, SettlementParty.Guest, null, "", null, null);

    [Fact]
    public void FinancialOperationIntentCodecRejectsWrongKindsAndUnsupportedPayloads()
    {
        var payload = FinancialOperationIntentCodec.Serialize(Kind, Payment);
        Assert.Throws<ArgumentException>(() => FinancialOperationIntentCodec.Serialize(FinancialOperationKind.RecordRefund, Payment));
        Assert.Throws<JsonException>(() => FinancialOperationIntentCodec.Deserialize(FinancialOperationKind.RecordRefund, payload));
        Assert.Throws<JsonException>(() => FinancialOperationIntentCodec.Deserialize(Kind, payload.Replace("\"v1\"", "\"v2\"")));
        Assert.Throws<JsonException>(() => FinancialOperationIntentCodec.Deserialize(Kind, "{\"v1\":{}}"));
        Assert.Throws<JsonException>(() => FinancialOperationIntentCodec.Deserialize(Kind, "[]"));
        Assert.Throws<JsonException>(() => FinancialOperationIntentCodec.Deserialize(Kind, payload.Insert(payload.Length - 2,
            ",\"StoragePath\":\"unexpected\",\"RawEvidence\":\"unexpected\"")));
        Assert.Throws<JsonException>(() => FinancialOperationIntentCodec.Deserialize(Kind, payload.Insert(payload.Length - 2,
            ",\"Amount\":0")));
        Assert.Throws<JsonException>(() => FinancialOperationIntentCodec.Deserialize(Kind, payload.Replace("\"MAD\"", "null")));
        Assert.Throws<ArgumentException>(() => FinancialOperationIntentCodec.Serialize(Kind, Payment with { Method = (PaymentMethod)99 }));
    }

    [Fact]
    public void FinancialOperationIntentCodecEnforcesExactPayloadLimit()
    {
        var overhead = FinancialOperationIntentCodec.Serialize(Kind, Payment).Length;
        var notes = new string('x', FinancialOperationIntentCodec.MaximumCharacters - overhead);
        var payload = FinancialOperationIntentCodec.Serialize(Kind, Payment with { Notes = notes });
        Assert.Equal(FinancialOperationIntentCodec.MaximumCharacters, payload.Length);
        Assert.Equal(notes, Assert.IsType<PaymentOperationIntent>(FinancialOperationIntentCodec.Deserialize(Kind, payload)).Notes);
        Assert.Throws<ArgumentException>(() => FinancialOperationIntentCodec.Serialize(Kind, Payment with { Notes = notes + "x" }));
        Assert.Throws<ArgumentException>(() => FinancialOperationIntentCodec.Deserialize(Kind, payload + " "));
    }
}
