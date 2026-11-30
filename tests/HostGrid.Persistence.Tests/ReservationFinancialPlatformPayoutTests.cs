using System.Net;
using HostGrid.Api.DTOs.Booking;
using HostGrid.Api.Entities.Booking;
using HostGrid.Api.Entities.System;
using HostGrid.Api.Enums;
using HostGrid.Api.Services;
using Microsoft.EntityFrameworkCore;

namespace HostGrid.Persistence.Tests;

public sealed partial class AuthenticationTests
{
    [Fact]
    public async Task FinancialPlatformPayoutRequiresExplicitIntent()
    {
        using var app = new Application(database.ConnectionString);
        using var client = Client(app);
        var (fixture, manager, route, id, day) = await SetupPlatformPayoutAsync(app, client);
        var before = await PeriodSnapshotAsync(fixture, id, includeMutable: true);
        var beforeSummary = await ReplaySummaryAsync(client, route, manager);

        using var missing = await Send(client, HttpMethod.Post, route + "/payments", manager,
            new PaymentWrite(1500m, "MAD", day, PaymentMethod.PlatformPayout, SettlementParty.Platform, null, null));
        Assert.Equal("payment_intent_required", await ErrorCode(missing, HttpStatusCode.BadRequest));

        using var unsupported = await Send(client, HttpMethod.Post, route + "/payments", manager,
            new PaymentWrite(1500m, "MAD", day, PaymentMethod.PlatformPayout, SettlementParty.Platform, null, null,
                Intent: (PaymentIntent)99));
        Assert.Equal("payment_intent_invalid", await ErrorCode(unsupported, HttpStatusCode.BadRequest));

        using var transfer = await Send(client, HttpMethod.Post, route + "/payments", manager,
            new PaymentWrite(1500m, "MAD", day, PaymentMethod.PlatformPayout, SettlementParty.Platform, null, null,
                Intent: PaymentIntent.ExistingFundsTransfer));
        Assert.Equal("financial_transfer_not_supported", await ErrorCode(transfer, HttpStatusCode.Conflict));

        using var contradictory = await Send(client, HttpMethod.Post, route + "/payments", manager,
            new PaymentWrite(1500m, "MAD", day, PaymentMethod.Cash, SettlementParty.Manager, null, null,
                Intent: PaymentIntent.ExistingFundsTransfer));
        Assert.Equal("financial_transfer_not_supported", await ErrorCode(contradictory, HttpStatusCode.Conflict));

        Assert.Equal(before, await PeriodSnapshotAsync(fixture, id, includeMutable: true));
        Assert.Equal(beforeSummary, await ReplaySummaryAsync(client, route, manager));
        await using var db = database.CreateContext(fixture.Manager.OrganizationId);
        Assert.False(await db.Set<ReservationPayment>().AnyAsync(p => p.ReservationId == id, Token));
        Assert.False(await db.Set<AuditLog>().AnyAsync(a => a.ResourceId == id && a.Action == "payment_recorded", Token));

        using var rejectedRetry = await Send(client, HttpMethod.Post, route + "/payments", manager,
            new PaymentWrite(1500m, "MAD", day, PaymentMethod.PlatformPayout, SettlementParty.Platform, null, null,
                IdempotencyKey: "retry-after-rejection", Intent: PaymentIntent.ExistingFundsTransfer));
        Assert.Equal("financial_transfer_not_supported", await ErrorCode(rejectedRetry, HttpStatusCode.Conflict));
        using var correctedRetry = await Send(client, HttpMethod.Post, route + "/payments", manager,
            new PaymentWrite(1500m, "MAD", day, PaymentMethod.PlatformPayout, SettlementParty.Platform, null, null,
                IdempotencyKey: "retry-after-rejection", Intent: PaymentIntent.NewGuestReceipt));
        Assert.Equal(HttpStatusCode.Created, correctedRetry.StatusCode);
        var stored = await db.Set<ReservationPayment>().SingleAsync(p => p.ReservationId == id, Token);
        Assert.Equal("retry-after-rejection", stored.IdempotencyKey);
        Assert.Equal(1, await db.Set<AuditLog>().CountAsync(a => a.ResourceId == id && a.Action == "payment_recorded", Token));
    }

    [Fact]
    public async Task FinancialPlatformPayoutNewGuestReceiptAccepted()
    {
        using var app = new Application(database.ConnectionString);
        using var client = Client(app);
        var (fixture, manager, route, id, day) = await SetupPlatformPayoutAsync(app, client);

        using var first = await Send(client, HttpMethod.Post, route + "/payments", manager,
            new PaymentWrite(1500m, "MAD", day, PaymentMethod.PlatformPayout, SettlementParty.Platform, null, null,
                IdempotencyKey: "platform-receipt", Intent: PaymentIntent.NewGuestReceipt));
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        var partial = await ReplaySummaryAsync(client, route, manager);
        Assert.Equal(1500m, partial.TotalPaymentsReceived);
        Assert.Equal(3500m, partial.OutstandingBalance);
        Assert.Equal(PaymentStatus.PartiallyPaid, partial.PaymentStatus);

        using var second = await Send(client, HttpMethod.Post, route + "/payments", manager,
            new PaymentWrite(3500m, "MAD", day, PaymentMethod.PlatformPayout, SettlementParty.Manager, null, null,
                IdempotencyKey: "platform-receipt-second", Intent: PaymentIntent.NewGuestReceipt));
        Assert.Equal(HttpStatusCode.Created, second.StatusCode);
        var full = await ReplaySummaryAsync(client, route, manager);
        Assert.Equal(5000m, full.TotalPaymentsReceived);
        Assert.Equal(0m, full.OutstandingBalance);
        Assert.Equal(PaymentStatus.Paid, full.PaymentStatus);

        await using var db = database.CreateContext(fixture.Manager.OrganizationId);
        var holders = await db.Set<ReservationPayment>().Where(p => p.ReservationId == id)
            .ToDictionaryAsync(p => p.Receiver, p => p.Amount, Token);
        Assert.Equal(3500m, holders[SettlementParty.Manager]);
        Assert.Equal(1500m, holders[SettlementParty.Platform]);
    }

    [Fact]
    public async Task FinancialPlatformPayoutExistingFundsTransferRejected()
    {
        using var app = new Application(database.ConnectionString);
        using var client = Client(app);
        var (fixture, manager, route, id, day) = await SetupPlatformPayoutAsync(app, client);
        using var receipt = await Send(client, HttpMethod.Post, route + "/payments", manager,
            new PaymentWrite(1500m, "MAD", day, PaymentMethod.PlatformPayout, SettlementParty.Platform, null, null,
                IdempotencyKey: "held-platform-receipt", Intent: PaymentIntent.NewGuestReceipt));
        Assert.Equal(HttpStatusCode.Created, receipt.StatusCode);

        var before = await PeriodSnapshotAsync(fixture, id, includeMutable: true);
        var beforeSummary = await ReplaySummaryAsync(client, route, manager);
        using var detail = await Send(client, HttpMethod.Get, route, manager);
        var beforeView = await Read<ReservationView>(detail);

        using var transfer = await Send(client, HttpMethod.Post, route + "/payments", manager,
            new PaymentWrite(1500m, "MAD", day, PaymentMethod.PlatformPayout, SettlementParty.Manager, null, null,
                IdempotencyKey: "held-platform-transfer", Intent: PaymentIntent.ExistingFundsTransfer));
        Assert.Equal("financial_transfer_not_supported", await ErrorCode(transfer, HttpStatusCode.Conflict));

        Assert.Equal(before, await PeriodSnapshotAsync(fixture, id, includeMutable: true));
        Assert.Equal(beforeSummary, await ReplaySummaryAsync(client, route, manager));
        using var afterDetail = await Send(client, HttpMethod.Get, route, manager);
        Assert.Equal(beforeView.Version, (await Read<ReservationView>(afterDetail)).Version);
        await using (var db = database.CreateContext(fixture.Manager.OrganizationId))
        {
            Assert.False(await db.Set<ReservationPayment>().AnyAsync(p => p.IdempotencyKey == "held-platform-transfer", Token));
            Assert.Equal(1, await db.Set<AuditLog>().CountAsync(a => a.ResourceId == id && a.Action == "payment_recorded", Token));
            Assert.Equal(1500m, await db.Set<ReservationPayment>().Where(p => p.ReservationId == id &&
                p.Receiver == SettlementParty.Platform).Select(p => p.Amount).SingleAsync(Token));
        }

        using var genuine = await Send(client, HttpMethod.Post, route + "/payments", manager,
            new PaymentWrite(3500m, "MAD", day, PaymentMethod.PlatformPayout, SettlementParty.Manager, null, null,
                IdempotencyKey: "genuine-new-receipt", Intent: PaymentIntent.NewGuestReceipt));
        Assert.Equal(HttpStatusCode.Created, genuine.StatusCode);
        var settled = await ReplaySummaryAsync(client, route, manager);
        Assert.Equal(5000m, settled.TotalPaymentsReceived);
        Assert.Equal(0m, settled.OutstandingBalance);
        Assert.Equal(PaymentStatus.Paid, settled.PaymentStatus);
    }

    [Fact]
    public async Task FinancialPlatformPayoutEquivalentReplaySafe()
    {
        using var app = new Application(database.ConnectionString);
        using var client = Client(app);
        var (fixture, manager, route, id, day) = await SetupPlatformPayoutAsync(app, client);
        var request = new PaymentWrite(1500m, "MAD", day, PaymentMethod.PlatformPayout, SettlementParty.Platform,
            null, null, IdempotencyKey: "platform-replay", Intent: PaymentIntent.NewGuestReceipt);
        using var created = await Send(client, HttpMethod.Post, route + "/payments", manager, request);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var paymentId = (await Read<PaymentView>(created)).Id;

        using var equivalent = await Send(client, HttpMethod.Post, route + "/payments", manager, request);
        Assert.Equal(paymentId, (await Read<PaymentView>(equivalent)).Id);
        using var legacyCompatible = await Send(client, HttpMethod.Post, route + "/payments", manager,
            request with { Intent = null });
        Assert.Equal(paymentId, (await Read<PaymentView>(legacyCompatible)).Id);
        using var divergent = await Send(client, HttpMethod.Post, route + "/payments", manager,
            request with { Intent = PaymentIntent.ExistingFundsTransfer });
        Assert.Equal("idempotency_conflict", await ErrorCode(divergent, HttpStatusCode.Conflict));

        await using var db = database.CreateContext(fixture.Manager.OrganizationId);
        Assert.Equal(1, await db.Set<ReservationPayment>().CountAsync(p => p.ReservationId == id, Token));
        Assert.Equal(1, await db.Set<AuditLog>().CountAsync(a => a.ResourceId == id && a.Action == "payment_recorded", Token));
    }

    [Fact]
    public async Task FinancialPlatformPayoutDivergentIntentRejected()
    {
        using var app = new Application(database.ConnectionString);
        using var client = Client(app);
        var (fixture, manager, route, id, day) = await SetupPlatformPayoutAsync(app, client);
        var request = new PaymentWrite(1500m, "MAD", day, PaymentMethod.PlatformPayout, SettlementParty.Platform,
            null, null, IdempotencyKey: "platform-divergent", Intent: PaymentIntent.NewGuestReceipt);
        using var created = await Send(client, HttpMethod.Post, route + "/payments", manager, request);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var paymentId = (await Read<PaymentView>(created)).Id;

        using var changedIntent = await Send(client, HttpMethod.Post, route + "/payments", manager,
            request with { Intent = PaymentIntent.ExistingFundsTransfer });
        Assert.Equal("idempotency_conflict", await ErrorCode(changedIntent, HttpStatusCode.Conflict));
        using var changedAmount = await Send(client, HttpMethod.Post, route + "/payments", manager,
            request with { Amount = 1600m });
        Assert.Equal("idempotency_conflict", await ErrorCode(changedAmount, HttpStatusCode.Conflict));
        using var freshKeyTransfer = await Send(client, HttpMethod.Post, route + "/payments", manager,
            request with { IdempotencyKey = "platform-divergent-transfer", Intent = PaymentIntent.ExistingFundsTransfer });
        Assert.Equal("financial_transfer_not_supported", await ErrorCode(freshKeyTransfer, HttpStatusCode.Conflict));

        await using var db = database.CreateContext(fixture.Manager.OrganizationId);
        var payment = Assert.Single(await db.Set<ReservationPayment>().Where(p => p.ReservationId == id).ToListAsync(Token));
        Assert.Equal(paymentId, payment.Id);
        Assert.False(payment.IsReversed);
        Assert.False(await db.Set<ReservationPayment>().AnyAsync(p => p.IdempotencyKey == "platform-divergent-transfer", Token));
        Assert.Equal(1, await db.Set<AuditLog>().CountAsync(a => a.ResourceId == id && a.Action == "payment_recorded", Token));
    }

    [Fact]
    public async Task FinancialLegacyPlatformPayoutReplayCompatible()
    {
        using var app = new Application(database.ConnectionString);
        using var client = Client(app);
        var (fixture, manager, route, id, day) = await SetupPlatformPayoutAsync(app, client);
        await using (var legacyDb = database.CreateContext(fixture.Manager.OrganizationId))
        {
            legacyDb.Add(new ReservationPayment
            {
                OrganizationId = fixture.Manager.OrganizationId,
                ReservationId = id,
                Amount = 1500m,
                Currency = "MAD",
                PaidOn = day,
                RecordedAt = day.ToDateTime(new TimeOnly(12, 0), DateTimeKind.Utc),
                RecordedBy = fixture.Manager.UserId,
                Method = PaymentMethod.PlatformPayout,
                Receiver = SettlementParty.Platform,
                IdempotencyKey = "legacy-platform"
            });
            await legacyDb.SaveChangesAsync(Token);
        }
        var request = new PaymentWrite(1500m, "MAD", day, PaymentMethod.PlatformPayout, SettlementParty.Platform,
            null, null, IdempotencyKey: "legacy-platform");
        using var historical = await Send(client, HttpMethod.Post, route + "/payments", manager, request);
        Assert.Equal(HttpStatusCode.Created, historical.StatusCode);
        var paymentId = (await Read<PaymentView>(historical)).Id;
        using var declared = await Send(client, HttpMethod.Post, route + "/payments", manager,
            request with { Intent = PaymentIntent.NewGuestReceipt });
        Assert.Equal(paymentId, (await Read<PaymentView>(declared)).Id);
        using var transfer = await Send(client, HttpMethod.Post, route + "/payments", manager,
            request with { Intent = PaymentIntent.ExistingFundsTransfer });
        Assert.Equal("idempotency_conflict", await ErrorCode(transfer, HttpStatusCode.Conflict));

        await using var db = database.CreateContext(fixture.Manager.OrganizationId);
        Assert.Equal(1, await db.Set<ReservationPayment>().CountAsync(p => p.ReservationId == id, Token));
        Assert.Equal(0, await db.Set<AuditLog>().CountAsync(a => a.ResourceId == id && a.Action == "payment_recorded", Token));
    }

    [Fact]
    public async Task FinancialPlatformPayoutCorrectionIntentEnforced()
    {
        using var app = new Application(database.ConnectionString);
        using var client = Client(app);
        var (fixture, manager, route, id, day) = await SetupPlatformPayoutAsync(app, client);
        var original = new PaymentWrite(800m, "MAD", day, PaymentMethod.Cash, SettlementParty.Manager, null, null);
        using var paid = await Send(client, HttpMethod.Post, route + "/payments", manager, original);
        Assert.Equal(HttpStatusCode.Created, paid.StatusCode);
        var paymentId = (await Read<PaymentView>(paid)).Id;
        var platformReplacement = original with { Method = PaymentMethod.PlatformPayout, Receiver = SettlementParty.Platform };

        using var missing = await Send(client, HttpMethod.Post, route + $"/payments/{paymentId}/correct", manager,
            new PaymentCorrectionWrite(paymentId, platformReplacement, "Synthetic correction"));
        Assert.Equal("payment_intent_required", await ErrorCode(missing, HttpStatusCode.BadRequest));
        using var transfer = await Send(client, HttpMethod.Post, route + $"/payments/{paymentId}/correct", manager,
            new PaymentCorrectionWrite(paymentId, platformReplacement with { Intent = PaymentIntent.ExistingFundsTransfer },
                "Synthetic correction"));
        Assert.Equal("financial_transfer_not_supported", await ErrorCode(transfer, HttpStatusCode.Conflict));

        await using (var db = database.CreateContext(fixture.Manager.OrganizationId))
        {
            var unchanged = await db.Set<ReservationPayment>().SingleAsync(p => p.Id == paymentId, Token);
            Assert.False(unchanged.IsReversed);
            Assert.Null(unchanged.ReplacedByPaymentId);
            Assert.Equal(1, await db.Set<ReservationPayment>().CountAsync(p => p.ReservationId == id, Token));
            Assert.Equal(0, await db.Set<AuditLog>().CountAsync(a => a.ResourceId == id && a.Action == "payment_corrected", Token));
        }

        using var corrected = await Send(client, HttpMethod.Post, route + $"/payments/{paymentId}/correct", manager,
            new PaymentCorrectionWrite(paymentId, platformReplacement with { Intent = PaymentIntent.NewGuestReceipt },
                "Valid platform correction"));
        Assert.Equal(HttpStatusCode.Created, corrected.StatusCode);
        var replacement = await Read<PaymentView>(corrected);
        Assert.Equal(paymentId, replacement.ReversesPaymentId);
        Assert.Equal(PaymentMethod.PlatformPayout, replacement.Method);
        Assert.Equal(SettlementParty.Platform, replacement.Receiver);

        using var backToCash = await Send(client, HttpMethod.Post, route + $"/payments/{replacement.Id}/correct", manager,
            new PaymentCorrectionWrite(replacement.Id, original with { Amount = 800m }, "Back to cash"));
        Assert.Equal(HttpStatusCode.Created, backToCash.StatusCode);
        Assert.Equal(PaymentMethod.Cash, (await Read<PaymentView>(backToCash)).Method);

        var summary = await ReplaySummaryAsync(client, route, manager);
        Assert.Equal(800m, summary.TotalPaymentsReceived);
        Assert.Equal(4200m, summary.OutstandingBalance);
        Assert.Equal(PaymentStatus.PartiallyPaid, summary.PaymentStatus);
    }

    [Fact]
    public async Task FinancialPlatformPayoutUnauthorizedReplayRejected()
    {
        using var app = new Application(database.ConnectionString);
        using var client = Client(app);
        var (fixture, manager, route, id, day) = await SetupPlatformPayoutAsync(app, client);
        var request = new PaymentWrite(1500m, "MAD", day, PaymentMethod.PlatformPayout, SettlementParty.Platform,
            null, null, IdempotencyKey: "platform-authorized", Intent: PaymentIntent.NewGuestReceipt);
        using var created = await Send(client, HttpMethod.Post, route + "/payments", manager, request);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var paymentId = (await Read<PaymentView>(created)).Id;

        var foreign = await AddAccountAsync(app, OrganizationRole.Manager);
        using var foreignClient = Client(app);
        var (outsider, _) = await EnrollAsync(foreignClient, foreign);
        using var ownerClient = Client(app);
        var (owner, _) = await LoginAsync(ownerClient, fixture.Owner);
        using var foreignReplay = await Send(foreignClient, HttpMethod.Post, route + "/payments", outsider.AccessToken, request);
        using var ownerReplay = await Send(ownerClient, HttpMethod.Post, route + "/payments", owner.AccessToken, request);
        using var wrongScope = await Send(foreignClient, HttpMethod.Post,
            Portfolio(foreign.OrganizationId, "reservations") + "/" + id + "/payments", outsider.AccessToken, request);
        Assert.Equal(HttpStatusCode.Forbidden, foreignReplay.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, ownerReplay.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, wrongScope.StatusCode);
        foreach (var denied in new[] { foreignReplay, ownerReplay, wrongScope })
            Assert.DoesNotContain(paymentId.ToString(), await denied.Content.ReadAsStringAsync(Token), StringComparison.OrdinalIgnoreCase);

        await using var db = database.CreateContext(fixture.Manager.OrganizationId);
        Assert.Equal(1, await db.Set<ReservationPayment>().CountAsync(p => p.ReservationId == id, Token));
    }

    private async Task<(BookingFixture Fixture, string? Manager, string Route, Guid Id, DateOnly Day)> SetupPlatformPayoutAsync(
        Application app, HttpClient client)
    {
        var fixture = await SeedAvailabilityAsync(app);
        var (manager, _) = await EnrollAsync(client, fixture.Manager);
        var day = PropertyAvailability.BusinessDate(DateTimeOffset.UtcNow);
        var start = new DateOnly(2035, 7, 10);
        var booking = FinancialBooking(fixture, start, start.AddDays(2)) with
        {
            Confirm = true, GrossAmount = 5000m
        };
        var (route, view) = await SeedFinancialRaceAsync(client, fixture, manager.AccessToken, booking, day, initiallyPaid: false);
        return (fixture, manager.AccessToken, route, view.Summary.Id, day);
    }
}
