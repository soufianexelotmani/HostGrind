using System.Net;
using HostGrid.Api.DTOs.Booking;
using HostGrid.Api.Entities.Booking;
using HostGrid.Api.Entities.Property;
using HostGrid.Api.Entities.System;
using HostGrid.Api.Enums;
using HostGrid.Api.Services;
using Microsoft.EntityFrameworkCore;

namespace HostGrid.Persistence.Tests;

public sealed partial class AuthenticationTests
{
    private static ReservationWrite FinancialBooking(BookingFixture fixture, DateOnly start, DateOnly end) =>
        Booking(fixture, start, end) with
        { Mode = RevenueInputMode.GrossWithFees, GrossAmount = 100m, PlatformFees = 0m, NetAmount = null };

    [Fact]
    public async Task FinancialReferenceCancellationSettlementScenario()
    {
        using var app = new Application(database.ConnectionString);
        using var client = Client(app);
        var fixture = await SeedAvailabilityAsync(app);
        var (manager, _) = await EnrollAsync(client, fixture.Manager);
        var cashDate = new DateOnly(2025, 2, 10);
        var start = new DateOnly(2035, 2, 10);
        var booking = Booking(fixture, start, start.AddDays(2)) with
        {
            Confirm = true, Mode = RevenueInputMode.GrossWithFees, GrossAmount = 5000m, PlatformFees = 500m, NetAmount = null
        };
        var (route, before) = await SeedFinancialRaceAsync(client, fixture, manager.AccessToken, booking, cashDate);
        var id = before.Summary.Id;
        Assert.Equal(20m, before.CommissionRate);
        var currentDate = PropertyAvailability.BusinessDate(DateTimeOffset.UtcNow);
        await using (var db = database.CreateContext(fixture.Manager.OrganizationId))
        {
            var previous = await db.Set<CommissionRateHistory>().SingleAsync(r => r.PropertyId == fixture.Property, Token);
            previous.EffectiveTo = currentDate;
            db.Add(new CommissionRateHistory { OrganizationId = fixture.Manager.OrganizationId, PropertyId = fixture.Property,
                EffectiveFrom = currentDate, Rate = 25m });
            await db.SaveChangesAsync(Token);
        }

        using var cancelled = await Send(client, HttpMethod.Post, route + "/cancel", manager.AccessToken,
            new CancellationWrite(before.Version, CancellationInitiator.Manager, "Synthetic cancellation", 1000m, 100m, true, start, null));
        Assert.Equal(HttpStatusCode.OK, cancelled.StatusCode);
        await AssertStage(0m, 2000m, PaymentStatus.Paid);

        var refund = new RefundWrite(800m, "MAD", cashDate, PaymentMethod.Cash, SettlementParty.Manager, "External settlement", null, null, null);
        using var first = await Send(client, HttpMethod.Post, route + "/refunds", manager.AccessToken, refund);
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        await AssertStage(800m, 1200m, PaymentStatus.PartiallyRefunded);

        using var second = await Send(client, HttpMethod.Post, route + "/refunds", manager.AccessToken, refund with { Amount = 1200m });
        Assert.Equal(HttpStatusCode.Created, second.StatusCode);
        await AssertStage(2000m, 0m, PaymentStatus.PartiallyRefunded);
        string beforeRejection = await PeriodSnapshotAsync(fixture, id, includeMutable: true);
        using var excess = await Send(client, HttpMethod.Post, route + "/refunds", manager.AccessToken, refund with { Amount = 1m });
        Assert.Equal("refund_exceeds_eligible", await ErrorCode(excess, HttpStatusCode.Conflict));
        Assert.Equal(beforeRejection, await PeriodSnapshotAsync(fixture, id, includeMutable: true));

        await using var persisted = database.CreateContext(fixture.Manager.OrganizationId);
        Assert.Equal(25m, await persisted.Set<CommissionRateHistory>().Where(r => r.PropertyId == fixture.Property && r.EffectiveTo == null)
            .Select(r => r.Rate).SingleAsync(Token));
        Assert.Equal(2, await persisted.Set<AuditLog>().CountAsync(a => a.ResourceId == id && a.Action == "refund_recorded", Token));
        Assert.Equal(1, await persisted.Set<AuditLog>().CountAsync(a => a.ResourceId == id && a.Action == "reservation_cancelled", Token));
        Assert.Equal(1, await persisted.Set<AuditLog>().CountAsync(a => a.ResourceId == id && a.Action == "payment_recorded", Token));
        using var rebook = await Send(client, HttpMethod.Post, Portfolio(fixture.Manager.OrganizationId, "reservations"),
            manager.AccessToken, booking);
        Assert.Equal(HttpStatusCode.Created, rebook.StatusCode);

        async Task AssertStage(decimal refunded, decimal payable, PaymentStatus status)
        {
            var summary = await ReplaySummaryAsync(client, route, manager.AccessToken);
            Assert.Equal(5000m, summary.OriginalGrossAmount);
            Assert.Equal(500m, summary.OriginalPlatformFees);
            Assert.Equal(4500m, summary.OriginalNetPlatformRevenue);
            Assert.Equal(900m, summary.OriginalCommissionAmount);
            Assert.Equal(1000m, summary.CurrentGuestAmountDue);
            Assert.Equal(900m, summary.CurrentNetPlatformRevenue);
            Assert.Equal(180m, summary.CommissionAmount);
            Assert.Equal(720m, summary.OwnerShareBeforeCharges);
            Assert.Equal(3000m, summary.TotalPaymentsReceived);
            Assert.Equal(refunded, summary.TotalRefundsExecuted);
            Assert.Equal(3000m - refunded, summary.NetCashReceived);
            Assert.Equal(0m, summary.OutstandingBalance);
            Assert.Equal(payable, summary.RefundPayable);
            Assert.Equal(status, summary.PaymentStatus);
            await using var db = database.CreateContext(fixture.Manager.OrganizationId);
            var stored = await db.Set<Reservation>().SingleAsync(r => r.Id == id, Token);
            Assert.Equal(start, stored.CheckInDate);
            Assert.Equal(booking.CheckOutDate, stored.CheckOutDate);
            Assert.Equal(start, stored.AvailabilityReleasedFrom);
            Assert.Equal(20m, stored.CommissionRateSnapshot);
            Assert.Equal(status, stored.PaymentStatus);
            var price = await db.Set<ReservationPriceRevision>().Include(r => r.Nights).SingleAsync(r => r.ReservationId == id, Token);
            Assert.Equal(5000m, price.Nights.Sum(n => n.Amount));
            var cancellation = await db.Set<ReservationCancellation>().SingleAsync(c => c.ReservationId == id, Token);
            Assert.Equal(900m, cancellation.NetCancellationRevenue);
            Assert.Equal(180m, cancellation.CancellationCommission);
        }
    }

    [Fact]
    public async Task FinancialGrossPaymentHoldersAndDirectNetSemantics()
    {
        using var app = new Application(database.ConnectionString);
        using var client = Client(app);
        var fixture = await SeedAvailabilityAsync(app);
        var (manager, _) = await EnrollAsync(client, fixture.Manager);
        var day = new DateOnly(2025, 2, 10);
        var start = new DateOnly(2035, 3, 10);
        var booking = Booking(fixture, start, start.AddDays(2)) with
        {
            Confirm = true, Mode = RevenueInputMode.GrossWithFees, GrossAmount = 5000m, PlatformFees = 500m, NetAmount = null
        };
        var (route, view) = await SeedFinancialRaceAsync(client, fixture, manager.AccessToken, booking, day, initiallyPaid: false);
        var original = await ReplaySummaryAsync(client, route, manager.AccessToken);
        await Pay(route, 1500m, SettlementParty.Owner, PaymentMethod.Card);
        var partial = await ReplaySummaryAsync(client, route, manager.AccessToken);
        Assert.Equal(original with { TotalPaymentsReceived = 1500m, NetCashReceived = 1500m,
            OutstandingBalance = 3500m, PaymentStatus = PaymentStatus.PartiallyPaid }, partial);
        await Pay(route, 2000m, SettlementParty.Manager, PaymentMethod.BankTransfer);
        await Pay(route, 1500m, SettlementParty.Platform, PaymentMethod.PlatformPayout, PaymentIntent.NewGuestReceipt);
        var full = await ReplaySummaryAsync(client, route, manager.AccessToken);
        Assert.Equal(original with { TotalPaymentsReceived = 5000m, NetCashReceived = 5000m,
            OutstandingBalance = 0m, PaymentStatus = PaymentStatus.Paid }, full);
        await using var db = database.CreateContext(fixture.Manager.OrganizationId);
        var holders = await db.Set<ReservationPayment>().Where(p => p.ReservationId == view.Summary.Id)
            .ToDictionaryAsync(p => p.Receiver, p => p.Amount, Token);
        Assert.Equal(2000m, holders[SettlementParty.Manager]);
        Assert.Equal(1500m, holders[SettlementParty.Owner]);
        Assert.Equal(1500m, holders[SettlementParty.Platform]);
        using var extraReceipt = await Send(client, HttpMethod.Post, route + "/payments", manager.AccessToken,
            new PaymentWrite(1500m, "MAD", day, PaymentMethod.PlatformPayout, SettlementParty.Manager, null, null,
                Intent: PaymentIntent.NewGuestReceipt));
        Assert.Equal("payment_overpayment", await ErrorCode(extraReceipt, HttpStatusCode.Conflict));
        using var transfer = await Send(client, HttpMethod.Post, route + "/payments", manager.AccessToken,
            new PaymentWrite(1500m, "MAD", day, PaymentMethod.PlatformPayout, SettlementParty.Manager, null, null,
                Intent: PaymentIntent.ExistingFundsTransfer));
        Assert.Equal("financial_transfer_not_supported", await ErrorCode(transfer, HttpStatusCode.Conflict));

        var collection = Portfolio(fixture.Manager.OrganizationId, "reservations");
        var net = Booking(fixture, start.AddDays(3), start.AddDays(5)) with { Confirm = true, NetAmount = 500m };
        using var created = await Send(client, HttpMethod.Post, collection, manager.AccessToken, net);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var netRoute = collection + "/" + (await Read<Created>(created)).Id;
        var direct = await ReplaySummaryAsync(client, netRoute, manager.AccessToken);
        Assert.Null(direct.OriginalGrossAmount);
        Assert.Null(direct.OriginalPlatformFees);
        Assert.Null(direct.CurrentGuestAmountDue);
        Assert.Equal(500m, direct.CurrentNetPlatformRevenue);
        Assert.Equal(100m, direct.CommissionAmount);
        using var unknownPayment = await Send(client, HttpMethod.Post, netRoute + "/payments", manager.AccessToken,
            new PaymentWrite(200m, "MAD", day, PaymentMethod.Other, SettlementParty.Manager, null, null));
        Assert.Equal("financial_entitlement_unknown", await ErrorCode(unknownPayment, HttpStatusCode.Conflict));
        using var unearned = await Send(client, HttpMethod.Post, netRoute + "/refunds", manager.AccessToken,
            new RefundWrite(1m, "MAD", day, PaymentMethod.Cash, SettlementParty.Manager, "No payable", null, null, null));
        Assert.Equal("financial_entitlement_unknown", await ErrorCode(unearned, HttpStatusCode.Conflict));

        using var zero = await Send(client, HttpMethod.Post, collection, manager.AccessToken,
            FinancialBooking(fixture, start.AddDays(6), start.AddDays(8)) with { Confirm = true, GrossAmount = 0m });
        Assert.Equal(HttpStatusCode.Created, zero.StatusCode);
        Assert.Equal(PaymentStatus.Paid, (await ReplaySummaryAsync(client, collection + "/" + (await Read<Created>(zero)).Id,
            manager.AccessToken)).PaymentStatus);

        async Task Pay(string reservationRoute, decimal amount, SettlementParty receiver, PaymentMethod method,
            PaymentIntent? intent = null)
        {
            using var response = await Send(client, HttpMethod.Post, reservationRoute + "/payments", manager.AccessToken,
                new PaymentWrite(amount, "MAD", day, method, receiver, null, null, Intent: intent));
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FinancialPendingCancellationRequiresCommissionSnapshotForFee(bool delayedRelease)
    {
        using var app = new Application(database.ConnectionString);
        using var client = Client(app);
        var fixture = await SeedAvailabilityAsync(app);
        var (manager, _) = await EnrollAsync(client, fixture.Manager);
        var start = new DateOnly(2035, 4, 10);
        var collection = Portfolio(fixture.Manager.OrganizationId, "reservations");
        using var created = await Send(client, HttpMethod.Post, collection, manager.AccessToken, Booking(fixture, start, start.AddDays(2)));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var id = (await Read<Created>(created)).Id;
        using var detail = await Send(client, HttpMethod.Get, collection + "/" + id, manager.AccessToken);
        var view = await Read<ReservationView>(detail);
        var endpoint = collection + "/" + id + "/cancel";
        var valid = new CancellationWrite(view.Version, CancellationInitiator.Manager, "Synthetic cancellation", 0m, null, true, start, null);
        await Reject(valid with { RetainedFee = 50m }, "cancellation_commission_snapshot_required", HttpStatusCode.Conflict);
        await Reject(valid with { ActualPlatformFees = 1m }, "cancellation_platform_fees_exceed_revenue", HttpStatusCode.Conflict);
        await Reject(valid with { Reason = " " }, "cancellation_reason_required", HttpStatusCode.BadRequest);
        await Reject(valid with { Initiator = null }, "cancellation_initiator_required", HttpStatusCode.BadRequest);
        using var accepted = await Send(client, HttpMethod.Post, endpoint, manager.AccessToken, valid);
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        var cancellation = await Read<CancellationView>(accepted);
        Assert.Null(cancellation.CancellationCommission);
        Assert.Equal(start, cancellation.AvailabilityReleasedFrom);

        using var rebook = await Send(client, HttpMethod.Post, collection, manager.AccessToken,
            FinancialBooking(fixture, start, start.AddDays(2)));
        Assert.Equal(HttpStatusCode.Created, rebook.StatusCode);
        var pendingId = (await Read<Created>(rebook)).Id;
        using var pendingDetail = await Send(client, HttpMethod.Get, collection + "/" + pendingId, manager.AccessToken);
        var pending = await Read<ReservationView>(pendingDetail);
        using var withoutReleaseMetadata = await Send(client, HttpMethod.Post, collection + "/" + pendingId + "/cancel",
            manager.AccessToken, valid with { Version = pending.Version, ReleaseRemainingNights = delayedRelease,
                ReleaseDate = delayedRelease ? start.AddDays(1) : null });
        Assert.Equal(HttpStatusCode.OK, withoutReleaseMetadata.StatusCode);
        Assert.Equal(delayedRelease ? start.AddDays(1) : (DateOnly?)null,
            (await Read<CancellationView>(withoutReleaseMetadata)).AvailabilityReleasedFrom);
        using var rebookAgain = await Send(client, HttpMethod.Post, collection, manager.AccessToken,
            FinancialBooking(fixture, start, start.AddDays(2)));
        Assert.Equal(HttpStatusCode.Created, rebookAgain.StatusCode);

        async Task Reject(CancellationWrite input, string code, HttpStatusCode status)
        {
            using var response = await Send(client, HttpMethod.Post, endpoint, manager.AccessToken, input);
            Assert.Equal(code, await ErrorCode(response, status));
        }
    }

    [Fact]
    public async Task FinancialDirectNetUnknownGuestEntitlement()
    {
        using var app = new Application(database.ConnectionString);
        using var client = Client(app);
        var fixture = await SeedAvailabilityAsync(app);
        var (manager, _) = await EnrollAsync(client, fixture.Manager);
        var day = new DateOnly(2025, 2, 10);
        var start = new DateOnly(2035, 5, 10);
        var (route, view) = await SeedFinancialRaceAsync(client, fixture, manager.AccessToken,
            Booking(fixture, start, start.AddDays(2)) with { Confirm = true, NetAmount = 4250m }, day, initiallyPaid: false);
        var id = view.Summary.Id;
        var currentDate = PropertyAvailability.BusinessDate(DateTimeOffset.UtcNow);
        Guid historicId;
        await using (var db = database.CreateContext(fixture.Manager.OrganizationId))
        {
            var previous = await db.Set<CommissionRateHistory>().SingleAsync(r => r.PropertyId == fixture.Property, Token);
            previous.EffectiveTo = currentDate;
            db.Add(new CommissionRateHistory { OrganizationId = fixture.Manager.OrganizationId, PropertyId = fixture.Property,
                EffectiveFrom = currentDate, Rate = 25m });
            var historic = new ReservationPayment
            {
                OrganizationId = fixture.Manager.OrganizationId, ReservationId = id, Amount = 100m,
                Currency = "MAD", PaidOn = day, RecordedAt = day.ToDateTime(new(12, 0), DateTimeKind.Utc),
                RecordedBy = fixture.Manager.UserId, Method = PaymentMethod.Cash, Receiver = SettlementParty.Manager,
                IdempotencyKey = "historical-receipt"
            };
            db.Add(historic);
            await db.SaveChangesAsync(Token);
            historicId = historic.Id;
        }
        var summary = await ReplaySummaryAsync(client, route, manager.AccessToken);
        Assert.Equal(4250m, summary.CurrentNetPlatformRevenue);
        Assert.Equal(850m, summary.CommissionAmount);
        Assert.Equal(3400m, summary.OwnerShareBeforeCharges);
        Assert.Equal(20m, summary.CommissionRateSnapshot);
        Assert.Equal(100m, summary.NetCashReceived);
        Assert.False(summary.BalanceVerified);
        Assert.Equal(PaymentStatus.Unpaid, summary.PaymentStatus);
        using var jsonResponse = await Send(client, HttpMethod.Get, route + "/financial-summary", manager.AccessToken);
        using var json = System.Text.Json.JsonDocument.Parse(await jsonResponse.Content.ReadAsStringAsync(Token));
        foreach (var field in new[] { "originalGrossAmount", "originalPlatformFees", "currentGuestAmountDue", "outstandingBalance", "refundPayable" })
            Assert.Equal(System.Text.Json.JsonValueKind.Null, json.RootElement.GetProperty(field).ValueKind);

        var receipt = new PaymentWrite(50m, "MAD", day, PaymentMethod.Other, SettlementParty.Manager, null, null,
            IdempotencyKey: "new-cash");
        var before = await PeriodSnapshotAsync(fixture, id, includeMutable: true);
        using var pay = await Send(client, HttpMethod.Post, route + "/payments", manager.AccessToken, receipt);
        Assert.Equal("financial_entitlement_unknown", await ErrorCode(pay, HttpStatusCode.Conflict));
        using var refund = await Send(client, HttpMethod.Post, route + "/refunds", manager.AccessToken,
            new RefundWrite(50m, "MAD", day, PaymentMethod.Cash, SettlementParty.Manager, "External", null, null, null, "new-refund"));
        Assert.Equal("financial_entitlement_unknown", await ErrorCode(refund, HttpStatusCode.Conflict));
        using var increase = await Send(client, HttpMethod.Post, route + $"/payments/{historicId}/correct", manager.AccessToken,
            new PaymentCorrectionWrite(historicId, receipt with { Amount = 101m }, "Increase historical receipt"));
        Assert.Equal("financial_entitlement_unknown", await ErrorCode(increase, HttpStatusCode.Conflict));
        Assert.Equal(before, await PeriodSnapshotAsync(fixture, id, includeMutable: true));
        using var replay = await Send(client, HttpMethod.Post, route + "/payments", manager.AccessToken,
            receipt with { Amount = 100m, Method = PaymentMethod.Cash, IdempotencyKey = "historical-receipt" });
        Assert.Equal(HttpStatusCode.Created, replay.StatusCode);
        Assert.Equal(historicId, (await Read<PaymentView>(replay)).Id);
        using var cancel = await Send(client, HttpMethod.Post, route + "/cancel", manager.AccessToken,
            new CancellationWrite(view.Version, CancellationInitiator.Manager, "Synthetic cancellation", 0m, null, true, start, null));
        Assert.Equal(HttpStatusCode.OK, cancel.StatusCode);
        Assert.Equal(100m, (await ReplaySummaryAsync(client, route, manager.AccessToken)).RefundPayable);
    }

    [Fact]
    public async Task FinancialPaymentStatusPrecedence()
    {
        using var app = new Application(database.ConnectionString);
        using var client = Client(app);
        var fixture = await SeedAvailabilityAsync(app);
        var (manager, _) = await EnrollAsync(client, fixture.Manager);
        var day = new DateOnly(2025, 2, 10);
        var start = new DateOnly(2035, 6, 10);
        var (route, view) = await SeedFinancialRaceAsync(client, fixture, manager.AccessToken,
            FinancialBooking(fixture, start, start.AddDays(2)) with { Confirm = true, GrossAmount = 5000m }, day, initiallyPaid: false);
        var id = view.Summary.Id;
        var receipt = new PaymentWrite(1500m, "MAD", day, PaymentMethod.Other, SettlementParty.Manager, null, null);
        await AssertStatus(PaymentStatus.Unpaid, 5000m, 0m, 0m);
        using var first = await Send(client, HttpMethod.Post, route + "/payments", manager.AccessToken, receipt);
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        var originalId = (await Read<PaymentView>(first)).Id;
        await AssertStatus(PaymentStatus.PartiallyPaid, 5000m, 1500m, 0m);
        using var second = await Send(client, HttpMethod.Post, route + "/payments", manager.AccessToken, receipt with { Amount = 3500m });
        Assert.Equal(HttpStatusCode.Created, second.StatusCode);
        var secondId = (await Read<PaymentView>(second)).Id;
        await AssertStatus(PaymentStatus.Paid, 5000m, 5000m, 0m);
        using var reverse = await Send(client, HttpMethod.Post, route + $"/payments/{secondId}/reverse", manager.AccessToken,
            new PaymentReversalWrite(secondId, "Synthetic reversal"));
        Assert.Equal(HttpStatusCode.NoContent, reverse.StatusCode);
        await AssertStatus(PaymentStatus.PartiallyPaid, 5000m, 1500m, 0m);
        using var correct = await Send(client, HttpMethod.Post, route + $"/payments/{originalId}/correct", manager.AccessToken,
            new PaymentCorrectionWrite(originalId, receipt with { Amount = 3000m }, "Synthetic correction"));
        Assert.Equal(HttpStatusCode.Created, correct.StatusCode);
        var replacementId = (await Read<PaymentView>(correct)).Id;
        await AssertStatus(PaymentStatus.PartiallyPaid, 5000m, 3000m, 0m);

        using var detail = await Send(client, HttpMethod.Get, route, manager.AccessToken);
        var current = await Read<ReservationView>(detail);
        using var cancelled = await Send(client, HttpMethod.Post, route + "/cancel", manager.AccessToken,
            new CancellationWrite(current.Version, CancellationInitiator.Manager, "Synthetic cancellation", 0m, null, true, start, null));
        Assert.Equal(HttpStatusCode.OK, cancelled.StatusCode);
        using var refund = await Send(client, HttpMethod.Post, route + "/refunds", manager.AccessToken,
            new RefundWrite(3000m, "MAD", day, PaymentMethod.Cash, SettlementParty.Manager, "External full refund", null, null, replacementId));
        Assert.Equal(HttpStatusCode.Created, refund.StatusCode);
        await AssertStatus(PaymentStatus.Refunded, 0m, 3000m, 3000m);
        Assert.Equal(0m, (await ReplaySummaryAsync(client, route, manager.AccessToken)).RefundPayable);

        var collection = Portfolio(fixture.Manager.OrganizationId, "reservations");
        using var zero = await Send(client, HttpMethod.Post, collection, manager.AccessToken,
            FinancialBooking(fixture, start.AddDays(3), start.AddDays(5)) with { Confirm = true, GrossAmount = 0m });
        Assert.Equal(HttpStatusCode.Created, zero.StatusCode);
        var zeroId = (await Read<Created>(zero)).Id;
        Assert.Equal(PaymentStatus.Paid, (await ReplaySummaryAsync(client, collection + "/" + zeroId, manager.AccessToken)).PaymentStatus);
        await using var zeroDb = database.CreateContext(fixture.Manager.OrganizationId);
        Assert.Equal(PaymentStatus.Paid, await zeroDb.Set<Reservation>().Where(r => r.Id == zeroId).Select(r => r.PaymentStatus).SingleAsync(Token));

        async Task AssertStatus(PaymentStatus expected, decimal due, decimal payments, decimal refunds)
        {
            var summary = await ReplaySummaryAsync(client, route, manager.AccessToken);
            Assert.Equal(expected, summary.PaymentStatus);
            Assert.Equal(due, summary.CurrentGuestAmountDue);
            Assert.Equal(payments, summary.TotalPaymentsReceived);
            Assert.Equal(refunds, summary.TotalRefundsExecuted);
            Assert.Equal(payments - refunds, summary.NetCashReceived);
            await using var db = database.CreateContext(fixture.Manager.OrganizationId);
            Assert.Equal(expected, await db.Set<Reservation>().Where(r => r.Id == id).Select(r => r.PaymentStatus).SingleAsync(Token));
            if (payments > 0)
                Assert.Contains(await db.Set<ReservationPayment>().Where(p => p.ReservationId == id).ToListAsync(Token),
                    p => p.Method == PaymentMethod.Other && !p.IsReversed);
        }
    }

    [Theory]
    [InlineData(ReservationStatus.NoShow)]
    [InlineData(ReservationStatus.CheckedOut)]
    [InlineData(ReservationStatus.CheckedIn)]
    public async Task FinancialTerminalCancellationAndPaymentEligibility(ReservationStatus status)
    {
        using var app = new Application(database.ConnectionString);
        using var client = Client(app);
        var (fixture, manager, route, stay) = await SetupPeriodStayAsync(app, client, new(2025, 2, 15), status);
        var before = await PeriodSnapshotAsync(fixture, stay.Id, includeMutable: true);
        using var cancelled = await Send(client, HttpMethod.Post, route + "/cancel", manager, CancellationFor(stay));
        Assert.Equal("reservation_cancellation_not_allowed", await ErrorCode(cancelled, HttpStatusCode.Conflict));
        Assert.Equal(before, await PeriodSnapshotAsync(fixture, stay.Id, includeMutable: true));
        using var paid = await Send(client, HttpMethod.Post, route + "/payments", manager, PeriodPayment(new(2025, 2, 20)));
        if (status == ReservationStatus.NoShow)
        {
            Assert.Equal("payment_not_allowed", await ErrorCode(paid, HttpStatusCode.Conflict));
            Assert.Equal(before, await PeriodSnapshotAsync(fixture, stay.Id, includeMutable: true));
        }
        else
            Assert.Equal(HttpStatusCode.Created, paid.StatusCode);
    }

    [Fact]
    public async Task FinancialExpiredPendingRejectsNewPayment()
    {
        using var app = new Application(database.ConnectionString);
        using var client = Client(app);
        var (fixture, manager, route, stay) = await SetupPeriodStayAsync(app, client, new(2025, 2, 15), ReservationStatus.Pending);
        using var paid = await Send(client, HttpMethod.Post, route + "/payments", manager, PeriodPayment(new(2025, 2, 10)));
        Assert.Equal(HttpStatusCode.Created, paid.StatusCode);
        using var detail = await Send(client, HttpMethod.Get, route, manager);
        var current = await Read<ReservationView>(detail);
        using var expired = await Send(client, HttpMethod.Post, route + "/expire", manager,
            new ExpireReservation(current.Version, "Synthetic hold expired"));
        Assert.Equal(HttpStatusCode.NoContent, expired.StatusCode);
        var before = await PeriodSnapshotAsync(fixture, stay.Id, includeMutable: true);
        using var denied = await Send(client, HttpMethod.Post, route + "/payments", manager, PeriodPayment(new(2025, 2, 11)));
        Assert.Equal("payment_not_allowed", await ErrorCode(denied, HttpStatusCode.Conflict));
        Assert.Equal(before, await PeriodSnapshotAsync(fixture, stay.Id, includeMutable: true));
        var summary = await ReplaySummaryAsync(client, route, manager);
        Assert.Equal(0m, summary.CurrentGuestAmountDue);
        Assert.Equal(300m, summary.RefundPayable);
        await using var db = database.CreateContext(fixture.Manager.OrganizationId);
        Assert.Equal(summary.PaymentStatus, await db.Set<Reservation>().Where(r => r.Id == stay.Id).Select(r => r.PaymentStatus).SingleAsync(Token));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FinancialPaymentCorrectionPreservesExistingRefunds(bool linked)
    {
        using var app = new Application(database.ConnectionString);
        using var client = Client(app);
        var (fixture, manager, route, stay) = await SetupPeriodStayAsync(app, client, new(2025, 2, 15));
        var payment = PeriodPayment(new(2025, 2, 10), 800m);
        using var paid = await Send(client, HttpMethod.Post, route + "/payments", manager, payment);
        Assert.Equal(HttpStatusCode.Created, paid.StatusCode);
        var paymentId = (await Read<PaymentView>(paid)).Id;
        using var detail = await Send(client, HttpMethod.Get, route, manager);
        var view = await Read<ReservationView>(detail);
        using var cancelled = await Send(client, HttpMethod.Post, route + "/cancel", manager, CancellationFor(stay) with { Version = view.Version });
        Assert.Equal(HttpStatusCode.OK, cancelled.StatusCode);
        using var refunded = await Send(client, HttpMethod.Post, route + "/refunds", manager,
            new RefundWrite(250m, "MAD", payment.PaidOn, PaymentMethod.Cash, SettlementParty.Manager, "External", null, null, linked ? paymentId : null));
        Assert.Equal(HttpStatusCode.Created, refunded.StatusCode);
        var baseline = await PeriodSnapshotAsync(fixture, stay.Id, includeMutable: true);
        var code = linked ? "payment_linked_to_refund" : "payment_would_invalidate_refunds";
        using var reversal = await Send(client, HttpMethod.Post, route + $"/payments/{paymentId}/reverse", manager,
            new PaymentReversalWrite(paymentId, "Synthetic reversal"));
        Assert.Equal(code, await ErrorCode(reversal, HttpStatusCode.Conflict));
        using var invalid = await Send(client, HttpMethod.Post, route + $"/payments/{paymentId}/correct", manager,
            new PaymentCorrectionWrite(paymentId, payment with { Amount = linked ? 800m : 200m }, "Rejected correction"));
        Assert.Equal(code, await ErrorCode(invalid, HttpStatusCode.Conflict));
        Assert.Equal(baseline, await PeriodSnapshotAsync(fixture, stay.Id, includeMutable: true));
        await using (var rejectedDb = database.CreateContext(fixture.Manager.OrganizationId))
        {
            var unchanged = await rejectedDb.Set<ReservationPayment>().SingleAsync(p => p.Id == paymentId, Token);
            Assert.False(unchanged.IsReversed);
            Assert.Null(unchanged.ReplacedByPaymentId);
            Assert.Equal(1, await rejectedDb.Set<ReservationPayment>().CountAsync(p => p.ReservationId == stay.Id, Token));
            Assert.Equal(linked ? paymentId : null,
                (await rejectedDb.Set<ReservationRefund>().SingleAsync(r => r.ReservationId == stay.Id, Token)).PaymentId);
            Assert.Equal(0, await rejectedDb.Set<AuditLog>().CountAsync(a => a.ResourceId == stay.Id &&
                (a.Action == "payment_corrected" || a.Action == "payment_reversed"), Token));
            Assert.Equal(PaymentStatus.PartiallyRefunded, await rejectedDb.Set<Reservation>()
                .Where(r => r.Id == stay.Id).Select(r => r.PaymentStatus).SingleAsync(Token));
        }
        if (linked) return;

        using var corrected = await Send(client, HttpMethod.Post, route + $"/payments/{paymentId}/correct", manager,
            new PaymentCorrectionWrite(paymentId, payment with { Amount = 500m }, "Valid correction"));
        Assert.Equal(HttpStatusCode.Created, corrected.StatusCode);
        var replacement = await Read<PaymentView>(corrected);
        Assert.Equal(paymentId, replacement.ReversesPaymentId);
        var summary = await ReplaySummaryAsync(client, route, manager);
        Assert.Equal(250m, summary.NetCashReceived);
        Assert.Equal(50m, summary.RefundPayable);
        Assert.Equal(PaymentStatus.PartiallyRefunded, summary.PaymentStatus);
        await using var db = database.CreateContext(fixture.Manager.OrganizationId);
        var original = await db.Set<ReservationPayment>().SingleAsync(p => p.Id == paymentId, Token);
        Assert.True(original.IsReversed);
        Assert.Equal(replacement.Id, original.ReplacedByPaymentId);
        Assert.Null((await db.Set<ReservationRefund>().SingleAsync(r => r.ReservationId == stay.Id, Token)).PaymentId);
        Assert.Equal(1, await db.Set<AuditLog>().CountAsync(a => a.ResourceId == stay.Id && a.Action == "payment_corrected", Token));
    }

}
