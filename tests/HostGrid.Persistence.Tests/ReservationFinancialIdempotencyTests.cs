using System.Net;
using HostGrid.Api.DTOs.Booking;
using HostGrid.Api.Entities.Booking;
using HostGrid.Api.Entities.System;
using HostGrid.Api.Enums;
using HostGrid.Api.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace HostGrid.Persistence.Tests;

public sealed partial class AuthenticationTests
{
    [Fact]
    public Task FinancialConcurrentEquivalentPaymentRequests() => VerifyConcurrentReplayAsync(false);

    [Fact]
    public Task FinancialConcurrentEquivalentRefundRequests() => VerifyConcurrentReplayAsync(true);

    private async Task VerifyConcurrentReplayAsync(bool refund)
    {
        var gate = new FinancialLockGate();
        using var app = new Application(database.ConnectionString, bookingInterceptors: [gate]);
        using var client = Client(app);
        var (fixture, manager, route, id, day) = await PrepareReplayAsync(app, client, refund);
        var before = await ReplaySummaryAsync(client, route, manager);
        var endpoint = route + (refund ? "/refunds" : "/payments");
        Task<HttpResponseMessage> Submit() => Send(client, HttpMethod.Post, endpoint, manager, ReplayInput(refund, day));
        var (first, second) = await RunFinancialRaceAsync(gate, id, Submit, Submit);
        using var created = first;
        using var replay = second;
        Assert.Equal(await ReplayIdAsync(created, refund), await ReplayIdAsync(replay, refund));
        await AssertSingleReplayAsync(fixture, id, refund);
        var after = await ReplaySummaryAsync(client, route, manager);
        Assert.Equal(before.OriginalNetPlatformRevenue, after.OriginalNetPlatformRevenue);
        Assert.Equal(before.CommissionRateSnapshot, after.CommissionRateSnapshot);
        Assert.Equal(before.CommissionAmount, after.CommissionAmount);
        Assert.Equal(before.OwnerShareBeforeCharges, after.OwnerShareBeforeCharges);
        Assert.Equal(refund ? -800m : 800m, after.NetCashReceived - before.NetCashReceived);
        Assert.Equal(refund ? 0m : 800m, before.OutstandingBalance - after.OutstandingBalance);
        Assert.Equal(refund ? 800m : 0m, before.RefundPayable - after.RefundPayable);
        await using var db = database.CreateContext(fixture.Manager.OrganizationId);
        if (refund)
        {
            var cancellation = await db.Set<ReservationCancellation>().SingleAsync(c => c.ReservationId == id, Token);
            Assert.Equal(900m, cancellation.NetCancellationRevenue);
            Assert.Equal(180m, cancellation.CancellationCommission);
            Assert.Equal(720m, cancellation.NetCancellationRevenue - cancellation.CancellationCommission);
        }
    }

    [Fact]
    public async Task FinancialPaymentIdempotencyContentConflict()
    {
        using var app = new Application(database.ConnectionString);
        using var client = Client(app);
        var (fixture, manager, route, id, day) = await PrepareReplayAsync(app, client, false);
        var input = (PaymentWrite)ReplayInput(false, day);
        var conflicts = new[]
        {
            input with { Amount = 810m }, input with { Currency = "USD" }, input with { PaidOn = day.AddDays(-1) },
            input with { Method = PaymentMethod.BankTransfer }, input with { Receiver = SettlementParty.Owner },
            input with { Reference = "different" }, input with { Notes = "different" }, input with { EvidenceFileId = Guid.NewGuid() }
        };
        await AssertReplayConflictsAsync(client, manager, route, false, input,
            input with { IdempotencyKey = "  replay-key  ", Reference = " ref ", Notes = " notes " }, conflicts);
        await AssertSingleReplayAsync(fixture, id, false);
    }

    [Fact]
    public async Task FinancialRefundIdempotencyContentConflict()
    {
        using var app = new Application(database.ConnectionString);
        using var client = Client(app);
        var (fixture, manager, route, id, day) = await PrepareReplayAsync(app, client, true);
        await using var db = database.CreateContext(fixture.Manager.OrganizationId);
        var payment = await db.Set<ReservationPayment>().SingleAsync(p => p.ReservationId == id, Token);
        var input = ((RefundWrite)ReplayInput(true, day)) with { PaymentId = payment.Id };
        var conflicts = new[]
        {
            input with { Amount = 810m }, input with { Currency = "USD" }, input with { RefundedOn = day.AddDays(-1) },
            input with { Method = PaymentMethod.BankTransfer }, input with { Payer = SettlementParty.Owner },
            input with { Reason = "different" }, input with { Reference = "different" }, input with { EvidenceFileId = Guid.NewGuid() },
            input with { PaymentId = null }
        };
        await AssertReplayConflictsAsync(client, manager, route, true, input,
            input with { IdempotencyKey = "  replay-key  ", Reference = " ref ", Reason = " reason " }, conflicts);
        await AssertSingleReplayAsync(fixture, id, true);
    }

    [Fact]
    public async Task FinancialUnauthorizedIdempotentReplayRejected()
    {
        using var app = new Application(database.ConnectionString);
        using var client = Client(app);
        var (fixture, manager, route, id, day) = await PrepareReplayAsync(app, client, true);
        // The original payment predates cancellation. A replay stays valid even after that status change.
        var originalPayment = new PaymentWrite(3000m, "MAD", day, PaymentMethod.Cash, SettlementParty.Manager,
            null, null, IdempotencyKey: "original-payment");
        var originalRefund = ReplayInput(true, day);
        using (var created = await Send(client, HttpMethod.Post, route + "/refunds", manager, originalRefund))
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        using (var replay = await Send(client, HttpMethod.Post, route + "/payments", manager, originalPayment))
            Assert.Equal(HttpStatusCode.Created, replay.StatusCode);

        var foreign = await AddAccountAsync(app, OrganizationRole.Manager);
        using var foreignClient = Client(app);
        var (outsider, _) = await EnrollAsync(foreignClient, foreign);
        using var ownerClient = Client(app);
        var (owner, _) = await LoginAsync(ownerClient, fixture.Owner);
        foreach (var (suffix, body) in new (string, object)[]
                 { ("/payments", originalPayment), ("/refunds", originalRefund) })
        {
            using var foreignReplay = await Send(foreignClient, HttpMethod.Post, route + suffix, outsider.AccessToken, body);
            using var ownerReplay = await Send(ownerClient, HttpMethod.Post, route + suffix, owner.AccessToken, body);
            using var wrongScope = await Send(foreignClient, HttpMethod.Post,
                Portfolio(foreign.OrganizationId, "reservations") + "/" + id + suffix, outsider.AccessToken, body);
            Assert.Equal(HttpStatusCode.Forbidden, foreignReplay.StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, ownerReplay.StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, wrongScope.StatusCode);
            foreach (var denied in new[] { foreignReplay, ownerReplay, wrongScope })
                Assert.DoesNotContain("evidenceFileId", await denied.Content.ReadAsStringAsync(Token), StringComparison.OrdinalIgnoreCase);
        }
        await AssertSingleReplayAsync(fixture, id, true);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FinancialIdempotencyRetryAfterRollback(bool refund)
    {
        var fail = new RejectIdempotentSave();
        using var app = new Application(database.ConnectionString, bookingInterceptors: [fail]);
        using var client = Client(app);
        var (fixture, manager, route, id, day) = await PrepareReplayAsync(app, client, refund);
        using var detail = await Send(client, HttpMethod.Get, route, manager);
        var before = await Read<ReservationView>(detail);
        var summary = await ReplaySummaryAsync(client, route, manager);
        var input = ReplayInput(refund, day);
        var endpoint = route + (refund ? "/refunds" : "/payments");
        fail.Action = refund ? "refund_recorded" : "payment_recorded";
        using var failed = await Send(client, HttpMethod.Post, endpoint, manager, input);
        Assert.Equal(HttpStatusCode.InternalServerError, failed.StatusCode);
        Assert.True(fail.Triggered);
        await AssertFinancialRollbackAsync(fixture, id, before.Version, refund);
        Assert.Equal(summary, await ReplaySummaryAsync(client, route, manager));

        fail.Action = null;
        using var retry = await Send(client, HttpMethod.Post, endpoint, manager, input);
        using var replay = await Send(client, HttpMethod.Post, endpoint, manager, input);
        Assert.Equal(await ReplayIdAsync(retry, refund), await ReplayIdAsync(replay, refund));
        await AssertSingleReplayAsync(fixture, id, refund);
    }

    private async Task<(BookingFixture Fixture, string? Manager, string Route, Guid Id, DateOnly Day)> PrepareReplayAsync(
        Application app, HttpClient client, bool refund)
    {
        var fixture = await SeedAvailabilityAsync(app);
        var (manager, _) = await EnrollAsync(client, fixture.Manager);
        var day = PropertyAvailability.BusinessDate(DateTimeOffset.UtcNow);
        var booking = FinancialBooking(fixture, day.AddDays(5), day.AddDays(7)) with { Confirm = true, GrossAmount = 5000m };
        var (route, before) = await SeedFinancialRaceAsync(client, fixture, manager.AccessToken, booking, day, initiallyPaid: false);
        var id = before.Summary.Id;
        if (refund)
        {
            using var paid = await Send(client, HttpMethod.Post, route + "/payments", manager.AccessToken,
                new PaymentWrite(3000m, "MAD", day, PaymentMethod.Cash, SettlementParty.Manager,
                    null, null, IdempotencyKey: "original-payment"));
            Assert.Equal(HttpStatusCode.Created, paid.StatusCode);
            using var detail = await Send(client, HttpMethod.Get, route, manager.AccessToken);
            var current = await Read<ReservationView>(detail);
            using var cancelled = await Send(client, HttpMethod.Post, route + "/cancel", manager.AccessToken,
                new CancellationWrite(current.Version, CancellationInitiator.Manager, "reason", 1000m, 100m, false, null, null));
            Assert.Equal(HttpStatusCode.OK, cancelled.StatusCode);
        }
        return (fixture, manager.AccessToken, route, id, day);
    }

    private static object ReplayInput(bool refund, DateOnly day) => refund
        ? new RefundWrite(800m, "MAD", day, PaymentMethod.Cash, SettlementParty.Manager, "reason", "ref", null, null, "replay-key")
        : new PaymentWrite(800m, "MAD", day, PaymentMethod.Cash, SettlementParty.Manager, "ref", "notes", IdempotencyKey: "replay-key");

    private static async Task<Guid> ReplayIdAsync(HttpResponseMessage response, bool refund)
    {
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return refund ? (await Read<RefundView>(response)).Id : (await Read<PaymentView>(response)).Id;
    }

    private static async Task<FinancialSummaryView> ReplaySummaryAsync(HttpClient client, string route, string? manager)
    {
        using var response = await Send(client, HttpMethod.Get, route + "/financial-summary", manager);
        return await Read<FinancialSummaryView>(response);
    }

    private static async Task AssertReplayConflictsAsync(HttpClient client, string? manager, string route,
        bool refund, object input, object normalized, IEnumerable<object> conflicts)
    {
        var endpoint = route + (refund ? "/refunds" : "/payments");
        using var created = await Send(client, HttpMethod.Post, endpoint, manager, input);
        var id = await ReplayIdAsync(created, refund);
        var before = await ReplaySummaryAsync(client, route, manager);
        using var equivalent = await Send(client, HttpMethod.Post, endpoint, manager, normalized);
        Assert.Equal(id, await ReplayIdAsync(equivalent, refund));
        foreach (var changed in conflicts)
        {
            using var denied = await Send(client, HttpMethod.Post, endpoint, manager, changed);
            Assert.Equal("idempotency_conflict", await ErrorCode(denied, HttpStatusCode.Conflict));
        }
        using var attached = await UploadEvidence(client, endpoint + "/" + id + "/evidence", manager, "receipt.pdf", EvidencePdf);
        Assert.Equal(HttpStatusCode.Created, attached.StatusCode);
        using var afterAttachment = await Send(client, HttpMethod.Post, endpoint, manager, input);
        Assert.Equal(id, await ReplayIdAsync(afterAttachment, refund));
        Assert.Equal(before, await ReplaySummaryAsync(client, route, manager));
    }

    private async Task AssertSingleReplayAsync(BookingFixture fixture, Guid id, bool refund)
    {
        await using var db = database.CreateContext(fixture.Manager.OrganizationId);
        var payment = await db.Set<ReservationPayment>().SingleAsync(p => p.ReservationId == id, Token);
        Assert.False(payment.IsReversed);
        Assert.Equal(refund ? "original-payment" : "replay-key", payment.IdempotencyKey);
        Assert.Equal(refund ? 3000m : 800m, payment.Amount);
        Assert.Equal(1, await db.Set<AuditLog>().CountAsync(a => a.ResourceId == id && a.Action == "payment_recorded", Token));
        var refunds = await db.Set<ReservationRefund>().Where(r => r.ReservationId == id).ToListAsync(Token);
        if (refund)
        {
            var entry = Assert.Single(refunds);
            Assert.False(entry.IsReversed);
            Assert.Equal("replay-key", entry.IdempotencyKey);
            Assert.Equal(800m, entry.Amount);
        }
        else
            Assert.Empty(refunds);
        Assert.Equal(refund ? 1 : 0, await db.Set<AuditLog>().CountAsync(a => a.ResourceId == id && a.Action == "refund_recorded", Token));
        var transitions = await db.Set<ReservationStatusHistory>().Where(h => h.ReservationId == id).ToListAsync(Token);
        Assert.Equal(refund ? 1 : 0, transitions.Count(h => h.NewStatus == ReservationStatus.Cancelled));
        Assert.Equal(1, await db.Set<ReservationPriceRevision>().CountAsync(r => r.ReservationId == id, Token));
    }

    private async Task AssertFinancialRollbackAsync(BookingFixture fixture, Guid id, byte[] version, bool refund)
    {
        await using var db = database.CreateContext(fixture.Manager.OrganizationId);
        Assert.Equal(version, await db.Set<Reservation>().Where(r => r.Id == id).Select(r => r.RowVersion).SingleAsync(Token));
        Assert.Equal(refund ? 1 : 0, await db.Set<ReservationPayment>().CountAsync(p => p.ReservationId == id, Token));
        Assert.False(await db.Set<ReservationRefund>().AnyAsync(r => r.ReservationId == id, Token));
        Assert.False(await db.Set<ReservationPayment>().AnyAsync(p => p.ReservationId == id && p.IdempotencyKey == "replay-key", Token));
        Assert.Equal(refund ? 1 : 0, await db.Set<AuditLog>().CountAsync(a => a.ResourceId == id && a.Action == "payment_recorded", Token));
        Assert.False(await db.Set<AuditLog>().AnyAsync(a => a.ResourceId == id && a.Action == "refund_recorded", Token));
    }

    private sealed class RejectIdempotentSave : SaveChangesInterceptor
    {
        internal string? Action { get; set; }
        internal bool Triggered { get; private set; }

        public override ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData,
            int result, CancellationToken cancellationToken = default)
        {
            if (Action is not null && eventData.Context!.ChangeTracker.Entries<AuditLog>()
                .Any(a => a.Entity.Action == Action))
            {
                Triggered = true;
                throw new DbUpdateException("Injected failure after the financial and audit saves.");
            }
            return base.SavedChangesAsync(eventData, result, cancellationToken);
        }
    }
}

