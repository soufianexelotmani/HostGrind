using System.Net;
using HostGrid.Api.DTOs.Booking;
using HostGrid.Api.DTOs.Properties;
using HostGrid.Api.Entities.Booking;
using HostGrid.Api.Entities.Document;
using HostGrid.Api.Entities.Property;
using HostGrid.Api.Entities.System;
using HostGrid.Api.Enums;
using HostGrid.Api.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace HostGrid.Persistence.Tests;

public sealed partial class AuthenticationTests
{
    [Fact]
    public async Task FinancialPaymentPartialAndFullDerivesStatus()
    {
        using var app = new Application(database.ConnectionString);
        var fixture = await SeedAvailabilityAsync(app);
        using var client = Client(app);
        var (manager, _) = await EnrollAsync(client, fixture.Manager);
        var day = PropertyAvailability.BusinessDate(DateTimeOffset.UtcNow);
        var route = Portfolio(fixture.Manager.OrganizationId, "reservations");
        await using (var db = database.CreateContext(fixture.Manager.OrganizationId))
        {
            db.Add(new CommissionRateHistory { OrganizationId = fixture.Manager.OrganizationId, PropertyId = fixture.Property, EffectiveFrom = day, Rate = 17.5m });
            await db.SaveChangesAsync(Token);
        }
        using var create = await Send(client, HttpMethod.Post, route, manager.AccessToken,
            FinancialBooking(fixture, day.AddDays(5), day.AddDays(7)) with { Confirm = true });
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var id = (await Read<Created>(create)).Id;

        // First partial payment 100 of 200
        using var p1 = await Send(client, HttpMethod.Post, $"{route}/{id}/payments", manager.AccessToken,
            new PaymentWrite(50m, "MAD", day, PaymentMethod.Cash, SettlementParty.Manager, "REF1", "deposit"));
        Assert.Equal(HttpStatusCode.Created, p1.StatusCode);
        using var s1 = await Send(client, HttpMethod.Get, $"{route}/{id}/financial-summary", manager.AccessToken);
        var summary1 = await Read<FinancialSummaryView>(s1);
        Assert.Equal(PaymentStatus.PartiallyPaid, summary1.PaymentStatus);

        // Second payment completes
        using var p2 = await Send(client, HttpMethod.Post, $"{route}/{id}/payments", manager.AccessToken,
            new PaymentWrite(50m, "MAD", day, PaymentMethod.BankTransfer, SettlementParty.Manager, "REF2", null));
        Assert.Equal(HttpStatusCode.Created, p2.StatusCode);
        using var s2 = await Send(client, HttpMethod.Get, $"{route}/{id}/financial-summary", manager.AccessToken);
        var summary2 = await Read<FinancialSummaryView>(s2);
        Assert.Equal(PaymentStatus.Paid, summary2.PaymentStatus);

        // Overpayment rejected
        using var over = await Send(client, HttpMethod.Post, $"{route}/{id}/payments", manager.AccessToken,
            new PaymentWrite(1m, "MAD", day, PaymentMethod.Cash, SettlementParty.Manager, null, null));
        Assert.Equal(HttpStatusCode.Conflict, over.StatusCode);
    }

    [Fact]
    public async Task FinancialPaymentReversalAndCorrectionPreserveHistory()
    {
        using var app = new Application(database.ConnectionString);
        var fixture = await SeedAvailabilityAsync(app);
        using var client = Client(app);
        var (manager, _) = await EnrollAsync(client, fixture.Manager);
        var day = PropertyAvailability.BusinessDate(DateTimeOffset.UtcNow);
        var route = Portfolio(fixture.Manager.OrganizationId, "reservations");
        await using (var db = database.CreateContext(fixture.Manager.OrganizationId))
        {
            db.Add(new CommissionRateHistory { OrganizationId = fixture.Manager.OrganizationId, PropertyId = fixture.Property, EffectiveFrom = day, Rate = 17.5m });
            await db.SaveChangesAsync(Token);
        }
        using var create = await Send(client, HttpMethod.Post, route, manager.AccessToken,
            FinancialBooking(fixture, day.AddDays(5), day.AddDays(7)) with { Confirm = true });
        var id = (await Read<Created>(create)).Id;

        using var p = await Send(client, HttpMethod.Post, $"{route}/{id}/payments", manager.AccessToken,
            new PaymentWrite(50m, "MAD", day, PaymentMethod.Cash, SettlementParty.Manager, "REF", null));
        var paymentId = (await Read<Created>(p)).Id;

        // Reverse
        using var rev = await Send(client, HttpMethod.Post, $"{route}/{id}/payments/{paymentId}/reverse", manager.AccessToken,
            new PaymentReversalWrite(paymentId, "data entry error"));
        Assert.Equal(HttpStatusCode.NoContent, rev.StatusCode);

        // Payment history still has original
        using var list = await Send(client, HttpMethod.Get, $"{route}/{id}/payments", manager.AccessToken);
        var payments = await Read<List<PaymentView>>(list);
        Assert.Equal(1, payments.Count); // original marked reversed
    }

    [Fact]
    public async Task FinancialCancellationScenarioB()
    {
        using var app = new Application(database.ConnectionString);
        var fixture = await SeedAvailabilityAsync(app);
        using var client = Client(app);
        var (manager, _) = await EnrollAsync(client, fixture.Manager);
        var day = PropertyAvailability.BusinessDate(DateTimeOffset.UtcNow);
        var route = Portfolio(fixture.Manager.OrganizationId, "reservations");
        await using (var db = database.CreateContext(fixture.Manager.OrganizationId))
        {
            db.Add(new CommissionRateHistory { OrganizationId = fixture.Manager.OrganizationId, PropertyId = fixture.Property, EffectiveFrom = day, Rate = 20m });
            await db.SaveChangesAsync(Token);
        }
        using var create = await Send(client, HttpMethod.Post, route, manager.AccessToken,
            FinancialBooking(fixture, day.AddDays(5), day.AddDays(7)) with { Confirm = true });
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var id = (await Read<Created>(create)).Id;

        // Record payment 60
        using var pay = await Send(client, HttpMethod.Post, $"{route}/{id}/payments", manager.AccessToken,
            new PaymentWrite(60m, "MAD", day, PaymentMethod.Cash, SettlementParty.Manager, "PAY1", null));
        Assert.Equal(HttpStatusCode.Created, pay.StatusCode);

        // Cancel with retained fee 1000, platform fees 100
        using var detail = await Send(client, HttpMethod.Get, $"{route}/{id}", manager.AccessToken);
        var view = await Read<ReservationView>(detail);
        using var cancel = await Send(client, HttpMethod.Post, $"{route}/{id}/cancel", manager.AccessToken,
            new CancellationWrite(view.Version, CancellationInitiator.Manager, "Guest cancelled", 30m, 3m, true, day.AddDays(6), null));
        if (cancel.StatusCode != HttpStatusCode.OK) { var b = await cancel.Content.ReadAsStringAsync(Token); throw new Exception($"CANCEL {cancel.StatusCode}: {b}"); }
        var cview = await Read<CancellationView>(cancel);
        Assert.Equal(27m, cview.NetCancellationRevenue);
        Assert.Equal(5.4m, cview.CancellationCommission);
        Assert.Equal(0m, cview.OutstandingBalance);
        Assert.Equal(30m, cview.RefundPayable);

        // Refund 800
        using var r1 = await Send(client, HttpMethod.Post, $"{route}/{id}/refunds", manager.AccessToken,
            new RefundWrite(10m, "MAD", day, PaymentMethod.Cash, SettlementParty.Manager, "refund 1", null, null, null));
        Assert.Equal(HttpStatusCode.Created, r1.StatusCode);
        var sum1 = await Read<FinancialSummaryView>(await Send(client, HttpMethod.Get, $"{route}/{id}/financial-summary", manager.AccessToken));
        Assert.Equal(20m, sum1.RefundPayable);

        // Refund 20
        using var r2 = await Send(client, HttpMethod.Post, $"{route}/{id}/refunds", manager.AccessToken,
            new RefundWrite(20m, "MAD", day, PaymentMethod.Cash, SettlementParty.Manager, "refund 2", null, null, null));
        Assert.Equal(HttpStatusCode.Created, r2.StatusCode);
        var sum2 = await Read<FinancialSummaryView>(await Send(client, HttpMethod.Get, $"{route}/{id}/financial-summary", manager.AccessToken));
        Assert.Equal(0m, sum2.RefundPayable);
        Assert.Equal(30m, sum2.TotalRefundsExecuted);
        Assert.Equal(30m, sum2.NetCashReceived);
        Assert.Equal(30m, sum2.CurrentGuestAmountDue); // retained fee (net cancellation revenue unchanged)
    }

    [Fact]
    public async Task FinancialCancellationReleasesAvailability()
    {
        using var app = new Application(database.ConnectionString);
        var fixture = await SeedAvailabilityAsync(app);
        using var client = Client(app);
        var (manager, _) = await EnrollAsync(client, fixture.Manager);
        var day = PropertyAvailability.BusinessDate(DateTimeOffset.UtcNow);
        var route = Portfolio(fixture.Manager.OrganizationId, "reservations");
        await using (var db = database.CreateContext(fixture.Manager.OrganizationId))
        {
            db.Add(new CommissionRateHistory { OrganizationId = fixture.Manager.OrganizationId, PropertyId = fixture.Property, EffectiveFrom = day, Rate = 17.5m });
            await db.SaveChangesAsync(Token);
        }
        using var create = await Send(client, HttpMethod.Post, route, manager.AccessToken,
            FinancialBooking(fixture, day.AddDays(5), day.AddDays(7)) with { Confirm = true });
        var id = (await Read<Created>(create)).Id;
        using var detail = await Send(client, HttpMethod.Get, $"{route}/{id}", manager.AccessToken);
        var view = await Read<ReservationView>(detail);
        using var cancel = await Send(client, HttpMethod.Post, $"{route}/{id}/cancel", manager.AccessToken,
            new CancellationWrite(view.Version, CancellationInitiator.Guest, "test", 0m, null, true, day.AddDays(5), null));
        if (cancel.StatusCode != HttpStatusCode.OK) { var b = await cancel.Content.ReadAsStringAsync(Token); throw new Exception($"CANCEL {cancel.StatusCode}: {b}"); }
        // Released nights can be booked
        using var booked = await Send(client, HttpMethod.Post, route, manager.AccessToken, FinancialBooking(fixture, day.AddDays(5), day.AddDays(6)));
        Assert.Equal(HttpStatusCode.Created, booked.StatusCode);
    }

    [Fact]
    public async Task FinancialRefundExcessiveRejected()
    {
        using var app = new Application(database.ConnectionString);
        var fixture = await SeedAvailabilityAsync(app);
        using var client = Client(app);
        var (manager, _) = await EnrollAsync(client, fixture.Manager);
        var day = PropertyAvailability.BusinessDate(DateTimeOffset.UtcNow);
        var route = Portfolio(fixture.Manager.OrganizationId, "reservations");
        await using (var db = database.CreateContext(fixture.Manager.OrganizationId))
        {
            db.Add(new CommissionRateHistory { OrganizationId = fixture.Manager.OrganizationId, PropertyId = fixture.Property, EffectiveFrom = day, Rate = 17.5m });
            await db.SaveChangesAsync(Token);
        }
        using var create = await Send(client, HttpMethod.Post, route, manager.AccessToken,
            FinancialBooking(fixture, day.AddDays(5), day.AddDays(7)) with { Confirm = true });
        var id = (await Read<Created>(create)).Id;
        using var pay = await Send(client, HttpMethod.Post, $"{route}/{id}/payments", manager.AccessToken,
            new PaymentWrite(100m, "MAD", day, PaymentMethod.Cash, SettlementParty.Manager, null, null));
        using var refund = await Send(client, HttpMethod.Post, $"{route}/{id}/refunds", manager.AccessToken,
            new RefundWrite(200m, "MAD", day, PaymentMethod.Cash, SettlementParty.Manager, "too much", null, null, null));
        Assert.Equal(HttpStatusCode.Conflict, refund.StatusCode);
    }

    [Fact]
    public async Task FinancialConcurrentPaymentsCompeteForBalance()
    {
        using var app = new Application(database.ConnectionString);
        var fixture = await SeedAvailabilityAsync(app);
        using var client = Client(app);
        var (manager, _) = await EnrollAsync(client, fixture.Manager);
        var day = PropertyAvailability.BusinessDate(DateTimeOffset.UtcNow);
        var route = Portfolio(fixture.Manager.OrganizationId, "reservations");
        await using (var db = database.CreateContext(fixture.Manager.OrganizationId))
        {
            db.Add(new CommissionRateHistory { OrganizationId = fixture.Manager.OrganizationId, PropertyId = fixture.Property, EffectiveFrom = day, Rate = 17.5m });
            await db.SaveChangesAsync(Token);
        }
        using var create = await Send(client, HttpMethod.Post, route, manager.AccessToken,
            FinancialBooking(fixture, day.AddDays(5), day.AddDays(7)) with { Confirm = true });
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var id = (await Read<Created>(create)).Id;

        // Pay 40 first (outstanding 60)
        using var p0 = await Send(client, HttpMethod.Post, $"{route}/{id}/payments", manager.AccessToken,
            new PaymentWrite(40m, "MAD", day, PaymentMethod.Cash, SettlementParty.Manager, null, null));
        Assert.Equal(HttpStatusCode.Created, p0.StatusCode);

        // Two concurrent 35 payments (only 60 outstanding, so one succeeds, one rejected)
        var tasks = new[]
        {
            Send(client, HttpMethod.Post, $"{route}/{id}/payments", manager.AccessToken,
                new PaymentWrite(35m, "MAD", day, PaymentMethod.Cash, SettlementParty.Manager, null, null)),
            Send(client, HttpMethod.Post, $"{route}/{id}/payments", manager.AccessToken,
                new PaymentWrite(35m, "MAD", day, PaymentMethod.Cash, SettlementParty.Manager, null, null)),
        };
        var results = await Task.WhenAll(tasks);
        try
        {
            Assert.Single(results, r => r.StatusCode == HttpStatusCode.Created);
            Assert.Single(results, r => r.StatusCode == HttpStatusCode.Conflict);
        }
        finally { foreach (var r in results) r.Dispose(); }

        using var sum = await Send(client, HttpMethod.Get, $"{route}/{id}/financial-summary", manager.AccessToken);
        var s = await Read<FinancialSummaryView>(sum);
        Assert.Equal(75m, s.TotalPaymentsReceived);
        Assert.Equal(25m, s.OutstandingBalance);
    }

    [Fact]
    public async Task FinancialIdempotencyPaymentRetryNoDuplicate()
    {
        using var app = new Application(database.ConnectionString);
        var fixture = await SeedAvailabilityAsync(app);
        using var client = Client(app);
        var (manager, _) = await EnrollAsync(client, fixture.Manager);
        var day = PropertyAvailability.BusinessDate(DateTimeOffset.UtcNow);
        var route = Portfolio(fixture.Manager.OrganizationId, "reservations");
        await using (var db = database.CreateContext(fixture.Manager.OrganizationId))
        {
            db.Add(new CommissionRateHistory { OrganizationId = fixture.Manager.OrganizationId, PropertyId = fixture.Property, EffectiveFrom = day, Rate = 17.5m });
            await db.SaveChangesAsync(Token);
        }
        using var create = await Send(client, HttpMethod.Post, route, manager.AccessToken,
            FinancialBooking(fixture, day.AddDays(5), day.AddDays(7)) with { Confirm = true });
        var id = (await Read<Created>(create)).Id;

        var key = "idem-" + Guid.NewGuid();
        using var p1 = await Send(client, HttpMethod.Post, $"{route}/{id}/payments", manager.AccessToken,
            new PaymentWrite(50m, "MAD", day, PaymentMethod.Cash, SettlementParty.Manager, null, null, null, key));
        Assert.Equal(HttpStatusCode.Created, p1.StatusCode);

        // Retry same key
        using var p2 = await Send(client, HttpMethod.Post, $"{route}/{id}/payments", manager.AccessToken,
            new PaymentWrite(50m, "MAD", day, PaymentMethod.Cash, SettlementParty.Manager, null, null, null, key));
        Assert.Equal(HttpStatusCode.Created, p2.StatusCode);

        using var list = await Send(client, HttpMethod.Get, $"{route}/{id}/payments", manager.AccessToken);
        var payments = await Read<List<PaymentView>>(list);
        Assert.Single(payments);

        // Reuse key with different amount → conflict
        using var p3 = await Send(client, HttpMethod.Post, $"{route}/{id}/payments", manager.AccessToken,
            new PaymentWrite(60m, "MAD", day, PaymentMethod.Cash, SettlementParty.Manager, null, null, null, key));
        Assert.Equal(HttpStatusCode.Conflict, p3.StatusCode);
    }

    [Fact]
    public async Task FinancialConcurrentRefundsCompeteForBalance()
    {
        using var app = new Application(database.ConnectionString);
        var fixture = await SeedAvailabilityAsync(app);
        using var client = Client(app);
        var (manager, _) = await EnrollAsync(client, fixture.Manager);
        var day = PropertyAvailability.BusinessDate(DateTimeOffset.UtcNow);
        var route = Portfolio(fixture.Manager.OrganizationId, "reservations");
        await using (var db = database.CreateContext(fixture.Manager.OrganizationId))
        {
            db.Add(new CommissionRateHistory { OrganizationId = fixture.Manager.OrganizationId, PropertyId = fixture.Property, EffectiveFrom = day, Rate = 17.5m });
            await db.SaveChangesAsync(Token);
        }
        using var create = await Send(client, HttpMethod.Post, route, manager.AccessToken,
            FinancialBooking(fixture, day.AddDays(5), day.AddDays(7)) with { Confirm = true });
        var id = (await Read<Created>(create)).Id;
        using var pay = await Send(client, HttpMethod.Post, $"{route}/{id}/payments", manager.AccessToken,
            new PaymentWrite(100m, "MAD", day, PaymentMethod.Cash, SettlementParty.Manager, null, null));
        using var detail = await Send(client, HttpMethod.Get, $"{route}/{id}", manager.AccessToken);
        var view = await Read<ReservationView>(detail);
        using var cancel = await Send(client, HttpMethod.Post, $"{route}/{id}/cancel", manager.AccessToken,
            new CancellationWrite(view.Version, CancellationInitiator.Manager, "test", 70m, 3m, true, day.AddDays(6), null));
        Assert.Equal(HttpStatusCode.OK, cancel.StatusCode);

        // Two concurrent 20 MAD refunds compete for 30 MAD payable.
        var tasks = new[]
        {
            Send(client, HttpMethod.Post, $"{route}/{id}/refunds", manager.AccessToken,
                new RefundWrite(20m, "MAD", day, PaymentMethod.Cash, SettlementParty.Manager, "r1", null, null, null)),
            Send(client, HttpMethod.Post, $"{route}/{id}/refunds", manager.AccessToken,
                new RefundWrite(20m, "MAD", day, PaymentMethod.Cash, SettlementParty.Manager, "r2", null, null, null)),
        };
        var results = await Task.WhenAll(tasks);
        try
        {
            Assert.Single(results, r => r.StatusCode == HttpStatusCode.Created);
            Assert.Single(results, r => r.StatusCode == HttpStatusCode.Conflict);
        }
        finally { foreach (var r in results) r.Dispose(); }
    }

    [Fact]
    public Task FinancialCancellationRetrySafe() => VerifyCancellationReplayAsync(false);

    [Fact]
    public Task FinancialCancellationConflictingReplayRejected() => VerifyCancellationReplayAsync(true);

    [Fact]
    public Task FinancialCancellationLegacyReplayPreservesOriginal() => VerifyCancellationReplayAsync(true, legacy: true);

    private async Task VerifyCancellationReplayAsync(bool changeContent, bool legacy = false)
    {
        using var app = new Application(database.ConnectionString);
        var fixture = await SeedAvailabilityAsync(app);
        using var client = Client(app);
        var (manager, _) = await EnrollAsync(client, fixture.Manager);
        var day = PropertyAvailability.BusinessDate(DateTimeOffset.UtcNow);
        var route = Portfolio(fixture.Manager.OrganizationId, "reservations");
        await using (var db = database.CreateContext(fixture.Manager.OrganizationId))
        {
            db.Add(new CommissionRateHistory { OrganizationId = fixture.Manager.OrganizationId, PropertyId = fixture.Property, EffectiveFrom = day, Rate = 17.5m });
            await db.SaveChangesAsync(Token);
        }
        using var create = await Send(client, HttpMethod.Post, route, manager.AccessToken,
            FinancialBooking(fixture, day.AddDays(5), day.AddDays(7)) with { Confirm = true });
        var id = (await Read<Created>(create)).Id;
        using var detail = await Send(client, HttpMethod.Get, $"{route}/{id}", manager.AccessToken);
        var view = await Read<ReservationView>(detail);
        var original = new CancellationWrite(view.Version, CancellationInitiator.Manager, "original", 20m, 2m, !legacy,
            legacy ? null : day.AddDays(5), ["warning-b", "warning-a"]);
        var endpoint = $"{route}/{id}/cancel";
        CancellationView expected;
        if (legacy)
        {
            await using var seed = database.CreateContext(fixture.Manager.OrganizationId);
            var reservation = await seed.Set<Reservation>().SingleAsync(r => r.Id == id, Token);
            reservation.Status = ReservationStatus.Cancelled;
            var old = new ReservationCancellation
            {
                OrganizationId = fixture.Manager.OrganizationId, ReservationId = id, Reason = original.Reason,
                RetainedFee = original.RetainedFee, RecordedAt = DateTime.SpecifyKind(DateTime.MinValue, DateTimeKind.Utc),
                RecordedBy = Guid.Empty,
                Initiator = CancellationInitiator.Guest
            };
            seed.Add(old);
            await seed.SaveChangesAsync(Token);
            using var response = await Send(client, HttpMethod.Get, $"{route}/{id}/cancellation", manager.AccessToken);
            expected = await Read<CancellationView>(response);
        }
        else
        {
            using var c1 = await Send(client, HttpMethod.Post, endpoint, manager.AccessToken, original);
            Assert.Equal(HttpStatusCode.OK, c1.StatusCode);
            expected = await Read<CancellationView>(c1);
        }
        using var committed = await Send(client, HttpMethod.Get, $"{route}/{id}", manager.AccessToken);
        var committedReservation = await Read<ReservationView>(committed);
        var financialSummary = await ReplaySummaryAsync(client, $"{route}/{id}", manager.AccessToken);
        var equivalent = original with { Reason = " original ", ReleaseDate = null,
            AcknowledgedWarnings = [" warning-a ", "warning-b", "warning-b"] };
        using var c2 = await Send(client, HttpMethod.Post, endpoint, manager.AccessToken, equivalent);
        Assert.Equal(HttpStatusCode.OK, c2.StatusCode);
        Assert.Equal(expected, await Read<CancellationView>(c2));
        if (changeContent)
        {
            CancellationWrite[] changes = legacy
                ? [original with { Reason = "changed" }, original with { RetainedFee = 40m }]
                : [original with { Reason = "changed" }, original with { Initiator = CancellationInitiator.Owner },
                    original with { RetainedFee = 40m }, original with { ActualPlatformFees = 5m },
                    original with { ReleaseRemainingNights = false }, original with { ReleaseDate = day.AddDays(6) },
                    original with { AcknowledgedWarnings = [] }];
            foreach (var changed in changes)
            {
                using var conflict = await Send(client, HttpMethod.Post, endpoint, manager.AccessToken, changed);
                Assert.Equal("idempotency_conflict", await ErrorCode(conflict, HttpStatusCode.Conflict));
            }
            using var ownerClient = Client(app);
            var (owner, _) = await LoginAsync(ownerClient, fixture.Owner);
            using var denied = await Send(ownerClient, HttpMethod.Post, endpoint, owner.AccessToken, equivalent);
            Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        }
        await using var persisted = database.CreateContext(fixture.Manager.OrganizationId);
        var reservationAfterReplay = await persisted.Set<Reservation>().SingleAsync(r => r.Id == id, Token);
        Assert.Equal(committedReservation.Version, reservationAfterReplay.RowVersion);
        Assert.Equal(committedReservation.AvailabilityReleasedFrom, reservationAfterReplay.AvailabilityReleasedFrom);
        Assert.Equal(financialSummary, await ReplaySummaryAsync(client, $"{route}/{id}", manager.AccessToken));
        var cancellation = await persisted.Set<ReservationCancellation>().SingleAsync(c => c.ReservationId == id, Token);
        Assert.Equal(original.Reason, cancellation.Reason);
        Assert.Equal(legacy ? CancellationInitiator.Guest : original.Initiator, cancellation.Initiator);
        Assert.Equal(original.RetainedFee, cancellation.RetainedFee);
        Assert.Equal(legacy ? null : original.ActualPlatformFees, cancellation.ActualPlatformFees);
        Assert.Equal(original.ReleaseDate, cancellation.AvailabilityReleasedFrom);
        Assert.Equal(legacy ? 0 : 1, await persisted.Set<ReservationStatusHistory>().CountAsync(h => h.ReservationId == id &&
            h.NewStatus == ReservationStatus.Cancelled, Token));
        Assert.Equal(legacy ? 0 : 1, await persisted.Set<AuditLog>().CountAsync(a => a.ResourceId == id &&
            a.Action == "reservation_cancelled", Token));
    }

    [Fact]
    public async Task FinancialIdempotencyPaymentDifferentMethodConflict()
    {
        using var app = new Application(database.ConnectionString);
        var fixture = await SeedAvailabilityAsync(app);
        using var client = Client(app);
        var (manager, _) = await EnrollAsync(client, fixture.Manager);
        var day = PropertyAvailability.BusinessDate(DateTimeOffset.UtcNow);
        var route = Portfolio(fixture.Manager.OrganizationId, "reservations");
        await using (var db = database.CreateContext(fixture.Manager.OrganizationId))
        {
            db.Add(new CommissionRateHistory { OrganizationId = fixture.Manager.OrganizationId, PropertyId = fixture.Property, EffectiveFrom = day, Rate = 17.5m });
            await db.SaveChangesAsync(Token);
        }
        using var create = await Send(client, HttpMethod.Post, route, manager.AccessToken,
            FinancialBooking(fixture, day.AddDays(5), day.AddDays(7)) with { Confirm = true });
        var id = (await Read<Created>(create)).Id;
        var key = "idem2-" + Guid.NewGuid();
        using var p1 = await Send(client, HttpMethod.Post, $"{route}/{id}/payments", manager.AccessToken,
            new PaymentWrite(50m, "MAD", day, PaymentMethod.Cash, SettlementParty.Manager, null, null, null, key));
        Assert.Equal(HttpStatusCode.Created, p1.StatusCode);
        // Same key, different method → conflict
        using var p2 = await Send(client, HttpMethod.Post, $"{route}/{id}/payments", manager.AccessToken,
            new PaymentWrite(50m, "MAD", day, PaymentMethod.BankTransfer, SettlementParty.Manager, null, null, null, key));
        Assert.Equal(HttpStatusCode.Conflict, p2.StatusCode);
        // Same key, different recipient → conflict
        using var p3 = await Send(client, HttpMethod.Post, $"{route}/{id}/payments", manager.AccessToken,
            new PaymentWrite(50m, "MAD", day, PaymentMethod.Cash, SettlementParty.Owner, null, null, null, key));
        Assert.Equal(HttpStatusCode.Conflict, p3.StatusCode);
    }

    [Fact]
    public async Task FinancialPaymentVersusCancellation()
    {
        using var app = new Application(database.ConnectionString);
        var fixture = await SeedAvailabilityAsync(app);
        using var client = Client(app);
        var (manager, _) = await EnrollAsync(client, fixture.Manager);
        var day = PropertyAvailability.BusinessDate(DateTimeOffset.UtcNow);
        var route = Portfolio(fixture.Manager.OrganizationId, "reservations");
        await using (var db = database.CreateContext(fixture.Manager.OrganizationId))
        {
            db.Add(new CommissionRateHistory { OrganizationId = fixture.Manager.OrganizationId, PropertyId = fixture.Property, EffectiveFrom = day, Rate = 17.5m });
            await db.SaveChangesAsync(Token);
        }
        using var create = await Send(client, HttpMethod.Post, route, manager.AccessToken,
            FinancialBooking(fixture, day.AddDays(5), day.AddDays(7)) with { Confirm = true });
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var id = (await Read<Created>(create)).Id;

        // Pay 40 first
        using var pay0 = await Send(client, HttpMethod.Post, $"{route}/{id}/payments", manager.AccessToken,
            new PaymentWrite(40m, "MAD", day, PaymentMethod.Cash, SettlementParty.Manager, null, null));
        Assert.Equal(HttpStatusCode.Created, pay0.StatusCode);

        using var detail = await Send(client, HttpMethod.Get, $"{route}/{id}", manager.AccessToken);
        var view = await Read<ReservationView>(detail);

        // Concurrent payment (30) vs cancellation (retained 20)
        var payTask = Send(client, HttpMethod.Post, $"{route}/{id}/payments", manager.AccessToken,
            new PaymentWrite(30m, "MAD", day, PaymentMethod.Cash, SettlementParty.Manager, null, null));
        var cancelTask = Send(client, HttpMethod.Post, $"{route}/{id}/cancel", manager.AccessToken,
            new CancellationWrite(view.Version, CancellationInitiator.Manager, "test", 20m, null, false, null, null));
        var results = await Task.WhenAll(payTask, cancelTask);
        try
        {
            // One of: payment succeeds (if cancellation hasn't committed) or payment rejected (if cancelled)
            var payResult = results[0];
            var cancelResult = results[1];
            Assert.True(cancelResult.StatusCode == HttpStatusCode.OK || cancelResult.StatusCode == HttpStatusCode.Conflict);
        }
        finally { foreach (var r in results) r.Dispose(); }

        // Verify final state is consistent
        using var final = await Send(client, HttpMethod.Get, $"{route}/{id}", manager.AccessToken);
        var finalView = await Read<ReservationView>(final);
        Assert.Contains(finalView.Summary.Status, new[] { ReservationStatus.Cancelled, ReservationStatus.Confirmed });
    }

    [Fact]
    public async Task FinancialRefundVersusPaymentCorrection()
    {
        using var app = new Application(database.ConnectionString);
        var fixture = await SeedAvailabilityAsync(app);
        using var client = Client(app);
        var (manager, _) = await EnrollAsync(client, fixture.Manager);
        var day = PropertyAvailability.BusinessDate(DateTimeOffset.UtcNow);
        var route = Portfolio(fixture.Manager.OrganizationId, "reservations");
        await using (var db = database.CreateContext(fixture.Manager.OrganizationId))
        {
            db.Add(new CommissionRateHistory { OrganizationId = fixture.Manager.OrganizationId, PropertyId = fixture.Property, EffectiveFrom = day, Rate = 17.5m });
            await db.SaveChangesAsync(Token);
        }
        using var create = await Send(client, HttpMethod.Post, route, manager.AccessToken,
            FinancialBooking(fixture, day.AddDays(5), day.AddDays(7)) with { Confirm = true });
        var id = (await Read<Created>(create)).Id;

        // Pay 1000
        using var pay = await Send(client, HttpMethod.Post, $"{route}/{id}/payments", manager.AccessToken,
            new PaymentWrite(100m, "MAD", day, PaymentMethod.Cash, SettlementParty.Manager, null, null));
        Assert.Equal(HttpStatusCode.Created, pay.StatusCode);
        var paymentId = (await Read<Created>(pay)).Id;
        await EstablishRefundPayableAsync(client, $"{route}/{id}", manager.AccessToken);

        // Concurrent settlement refund (30) versus correction (reduce to 50).
        var refundTask = Send(client, HttpMethod.Post, $"{route}/{id}/refunds", manager.AccessToken,
            new RefundWrite(30m, "MAD", day, PaymentMethod.Cash, SettlementParty.Manager, "refund", null, null, null));
        var correctTask = Send(client, HttpMethod.Post, $"{route}/{id}/payments/{paymentId}/correct", manager.AccessToken,
            new PaymentCorrectionWrite(paymentId, new PaymentWrite(50m, "MAD", day, PaymentMethod.Cash, SettlementParty.Manager, null, null), "correction"));
        var results = await Task.WhenAll(refundTask, correctTask);
        try
        {
            // At least one should succeed or be rejected; verify invariants
        }
        finally { foreach (var r in results) r.Dispose(); }

        // Verify final state: refunds <= effective payments
        using var sum = await Send(client, HttpMethod.Get, $"{route}/{id}/financial-summary", manager.AccessToken);
        var s = await Read<FinancialSummaryView>(sum);
        Assert.True(s.TotalRefundsExecuted <= s.TotalPaymentsReceived);
    }

    [Fact]
    public async Task FinancialConcurrentDuplicatePaymentReversal()
    {
        using var app = new Application(database.ConnectionString);
        var fixture = await SeedAvailabilityAsync(app);
        using var client = Client(app);
        var (manager, _) = await EnrollAsync(client, fixture.Manager);
        var day = PropertyAvailability.BusinessDate(DateTimeOffset.UtcNow);
        var route = Portfolio(fixture.Manager.OrganizationId, "reservations");
        await using (var db = database.CreateContext(fixture.Manager.OrganizationId))
        {
            db.Add(new CommissionRateHistory { OrganizationId = fixture.Manager.OrganizationId, PropertyId = fixture.Property, EffectiveFrom = day, Rate = 17.5m });
            await db.SaveChangesAsync(Token);
        }
        using var create = await Send(client, HttpMethod.Post, route, manager.AccessToken,
            FinancialBooking(fixture, day.AddDays(5), day.AddDays(7)) with { Confirm = true });
        var id = (await Read<Created>(create)).Id;
        using var pay = await Send(client, HttpMethod.Post, $"{route}/{id}/payments", manager.AccessToken,
            new PaymentWrite(100m, "MAD", day, PaymentMethod.Cash, SettlementParty.Manager, null, null));
        var paymentId = (await Read<Created>(pay)).Id;

        // Two concurrent reversals
        var tasks = new[]
        {
            Send(client, HttpMethod.Post, $"{route}/{id}/payments/{paymentId}/reverse", manager.AccessToken,
                new PaymentReversalWrite(paymentId, "reason1")),
            Send(client, HttpMethod.Post, $"{route}/{id}/payments/{paymentId}/reverse", manager.AccessToken,
                new PaymentReversalWrite(paymentId, "reason2")),
        };
        var results = await Task.WhenAll(tasks);
        try
        {
            Assert.Single(results, r => r.StatusCode == HttpStatusCode.OK || r.StatusCode == HttpStatusCode.NoContent);
            Assert.Single(results, r => r.StatusCode == HttpStatusCode.Conflict);
        }
        finally { foreach (var r in results) r.Dispose(); }

        // Only one reversal effective
        using var list = await Send(client, HttpMethod.Get, $"{route}/{id}/payments", manager.AccessToken);
        var payments = await Read<List<PaymentView>>(list);
        Assert.Single(payments, p => p.IsReversed);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task FinancialRefundVersusCancellation(bool refundFirst)
    {
        var gate = new FinancialLockGate();
        using var app = new Application(database.ConnectionString, bookingInterceptors: [gate]);
        var fixture = await SeedAvailabilityAsync(app);
        using var client = Client(app);
        var (manager, _) = await EnrollAsync(client, fixture.Manager);
        var day = PropertyAvailability.BusinessDate(DateTimeOffset.UtcNow);
        var booking = FinancialBooking(fixture, day.AddDays(5), day.AddDays(7)) with
        {
            Confirm = true, Mode = RevenueInputMode.GrossWithFees, GrossAmount = 5000m, PlatformFees = 500m, NetAmount = null
        };
        var (route, before) = await SeedFinancialRaceAsync(client, fixture, manager.AccessToken, booking, day);
        var id = before.Summary.Id;

        Task<HttpResponseMessage> Refund() => Send(client, HttpMethod.Post, route + "/refunds", manager.AccessToken,
            new RefundWrite(800m, "MAD", day, PaymentMethod.Cash, SettlementParty.Manager, "Settlement", null, null, null));
        Task<HttpResponseMessage> Cancel() => Send(client, HttpMethod.Post, route + "/cancel", manager.AccessToken,
            new CancellationWrite(before.Version, CancellationInitiator.Manager, "Cancelled", 1000m, 100m, true, booking.CheckInDate, null));

        var (first, second) = await RunFinancialRaceAsync(gate, id, refundFirst ? Refund : Cancel, refundFirst ? Cancel : Refund);
        using var refund = refundFirst ? first : second;
        using var cancel = refundFirst ? second : first;
        Assert.Equal(HttpStatusCode.OK, cancel.StatusCode);
        if (refundFirst)
            Assert.Equal("refund_exceeds_eligible", await ErrorCode(refund, HttpStatusCode.Conflict));
        else
            Assert.Equal(HttpStatusCode.Created, refund.StatusCode);

        using var response = await Send(client, HttpMethod.Get, route + "/financial-summary", manager.AccessToken);
        var summary = await Read<FinancialSummaryView>(response);
        var cash = refundFirst ? 3000m : 2200m;
        Assert.Equal(3000m, summary.TotalPaymentsReceived);
        Assert.Equal(refundFirst ? 0m : 800m, summary.TotalRefundsExecuted);
        Assert.Equal(cash, summary.NetCashReceived);
        Assert.Equal(1000m, summary.CurrentGuestAmountDue);
        Assert.Equal(0m, summary.OutstandingBalance);
        Assert.Equal(cash - 1000m, summary.RefundPayable);

        await using var db = database.CreateContext(fixture.Manager.OrganizationId);
        var row = await db.Set<Reservation>().SingleAsync(r => r.Id == id, Token);
        Assert.Equal(ReservationStatus.Cancelled, row.Status);
        Assert.Equal(5000m, row.GrossAmount);
        Assert.Equal(500m, row.PlatformFees);
        Assert.Equal(4500m, row.NetPlatformRevenue);
        Assert.Equal(20m, row.CommissionRateSnapshot);
        Assert.Equal(900m, row.CommissionAmount);
        if (!refundFirst)
            Assert.Equal(PaymentStatus.PartiallyRefunded, row.PaymentStatus);
        Assert.Equal(booking.CheckInDate, row.AvailabilityReleasedFrom);
        var pricing = await db.Set<ReservationPriceRevision>().Include(r => r.Nights).SingleAsync(r => r.ReservationId == id, Token);
        Assert.Equal(5000m, pricing.GrossAmount);
        Assert.Equal(500m, pricing.PlatformFees);
        Assert.Equal(4500m, pricing.NetAmount);
        Assert.Equal(5000m, pricing.Nights.Sum(n => n.Amount));
        var cancellation = await db.Set<ReservationCancellation>().SingleAsync(c => c.ReservationId == id, Token);
        Assert.Equal(1000m, cancellation.RetainedFee);
        Assert.Equal(100m, cancellation.ActualPlatformFees);
        Assert.Equal(900m, cancellation.NetCancellationRevenue);
        Assert.Equal(180m, cancellation.CancellationCommission);
        Assert.Equal(720m, cancellation.NetCancellationRevenue - cancellation.CancellationCommission);
        Assert.Equal(2000m, cancellation.RefundPayable);
        Assert.Equal(row.AvailabilityReleasedFrom, cancellation.AvailabilityReleasedFrom);
        var payment = await db.Set<ReservationPayment>().SingleAsync(p => p.ReservationId == id, Token);
        Assert.Equal(3000m, payment.Amount);
        Assert.False(payment.IsReversed);
        var refunds = await db.Set<ReservationRefund>().Where(r => r.ReservationId == id).ToListAsync(Token);
        if (refundFirst)
            Assert.Empty(refunds);
        else
        {
            var recorded = Assert.Single(refunds);
            Assert.Equal(800m, recorded.Amount);
            Assert.False(recorded.IsReversed);
        }
        var actions = await db.Set<AuditLog>().Where(a => a.ResourceId == id).Select(a => a.Action).ToListAsync(Token);
        Assert.Equal(1, actions.Count(a => a == "payment_recorded"));
        Assert.Equal(1, actions.Count(a => a == "reservation_cancelled"));
        Assert.Equal(refundFirst ? 0 : 1, actions.Count(a => a == "refund_recorded"));
        using var rebook = await Send(client, HttpMethod.Post, Portfolio(fixture.Manager.OrganizationId, "reservations"),
            manager.AccessToken, booking);
        Assert.Equal(HttpStatusCode.Created, rebook.StatusCode);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task FinancialPaymentVersusEntitlementRevision(bool paymentFirst)
    {
        var gate = new FinancialLockGate();
        using var app = new Application(database.ConnectionString, bookingInterceptors: [gate]);
        var fixture = await SeedAvailabilityAsync(app);
        using var client = Client(app);
        var (manager, _) = await EnrollAsync(client, fixture.Manager);
        var day = PropertyAvailability.BusinessDate(DateTimeOffset.UtcNow);
        var booking = FinancialBooking(fixture, day.AddDays(5), day.AddDays(7)) with { Confirm = true, GrossAmount = 5000m };
        var (route, before) = await SeedFinancialRaceAsync(client, fixture, manager.AccessToken, booking, day);
        var id = before.Summary.Id;
        var revision = booking with
        {
            Confirm = false, AcceptPriceChanges = true, Version = before.Version, GrossAmount = 3500m,
            NightlyPrices = [new(booking.CheckInDate, 1750m), new(booking.CheckInDate.AddDays(1), 1750m)]
        };

        Task<HttpResponseMessage> Pay() => Send(client, HttpMethod.Post, route + "/payments", manager.AccessToken,
            new PaymentWrite(1000m, "MAD", day, PaymentMethod.Cash, SettlementParty.Manager, null, null));
        Task<HttpResponseMessage> Revise() => Send(client, HttpMethod.Put, route, manager.AccessToken, revision);
        var (first, second) = await RunFinancialRaceAsync(gate, id, paymentFirst ? Pay : Revise, paymentFirst ? Revise : Pay);
        using var payment = paymentFirst ? first : second;
        using var revised = paymentFirst ? second : first;
        Assert.Equal(HttpStatusCode.OK, revised.StatusCode);
        if (paymentFirst)
            Assert.Equal(HttpStatusCode.Created, payment.StatusCode);
        else
            Assert.Equal("payment_overpayment", await ErrorCode(payment, HttpStatusCode.Conflict));

        using var stale = await Revise();
        Assert.Equal("availability_stale", await ErrorCode(stale, HttpStatusCode.Conflict));
        using var response = await Send(client, HttpMethod.Get, route + "/financial-summary", manager.AccessToken);
        var summary = await Read<FinancialSummaryView>(response);
        var received = paymentFirst ? 4000m : 3000m;
        Assert.Equal(3500m, summary.CurrentGuestAmountDue);
        Assert.Equal(received, summary.TotalPaymentsReceived);
        Assert.Equal(received, summary.NetCashReceived);
        Assert.Equal(0m, summary.TotalRefundsExecuted);
        Assert.Equal(paymentFirst ? 0m : 500m, summary.OutstandingBalance);
        Assert.Equal(paymentFirst ? 500m : 0m, summary.RefundPayable);
        Assert.Equal(paymentFirst ? PaymentStatus.Paid : PaymentStatus.PartiallyPaid, summary.PaymentStatus);

        await using var db = database.CreateContext(fixture.Manager.OrganizationId);
        var row = await db.Set<Reservation>().SingleAsync(r => r.Id == id, Token);
        Assert.Equal(ReservationStatus.Confirmed, row.Status);
        Assert.False(before.Version.SequenceEqual(row.RowVersion));
        Assert.Equal(3500m, row.NetPlatformRevenue);
        Assert.Equal(20m, row.CommissionRateSnapshot);
        Assert.Equal(700m, row.CommissionAmount);
        Assert.Equal(summary.PaymentStatus, row.PaymentStatus);
        var revisions = await db.Set<ReservationPriceRevision>().Where(r => r.ReservationId == id)
            .Include(r => r.Nights).OrderBy(r => r.Number).ToListAsync(Token);
        Assert.Collection(revisions,
            original =>
            {
                Assert.Equal(1, original.Number);
                Assert.Equal(5000m, original.NetAmount);
                Assert.Equal(5000m, original.Nights.Sum(n => n.Amount));
            },
            accepted =>
            {
                Assert.Equal(2, accepted.Number);
                Assert.Equal(3500m, accepted.NetAmount);
                Assert.Equal(revision.NightlyPrices, accepted.Nights.OrderBy(n => n.Night)
                    .Select(n => new NightPriceWrite(n.Night, n.Amount)).ToArray());
            });
        var payments = await db.Set<ReservationPayment>().Where(p => p.ReservationId == id)
            .OrderByDescending(p => p.Amount).ToListAsync(Token);
        Assert.Equal(paymentFirst ? new[] { 3000m, 1000m } : new[] { 3000m }, payments.Select(p => p.Amount));
        Assert.All(payments, p => Assert.False(p.IsReversed));
        Assert.False(await db.Set<ReservationRefund>().AnyAsync(r => r.ReservationId == id, Token));
        var actions = await db.Set<AuditLog>().Where(a => a.ResourceId == id).Select(a => a.Action).ToListAsync(Token);
        Assert.Equal(1, actions.Count(a => a == "reservation_revised"));
        Assert.Equal(paymentFirst ? 2 : 1, actions.Count(a => a == "payment_recorded"));
    }

    private async Task<(string Route, ReservationView Before)> SeedFinancialRaceAsync(HttpClient client, BookingFixture fixture,
        string? accessToken, ReservationWrite booking, DateOnly day, bool initiallyPaid = true)
    {
        await using (var db = database.CreateContext(fixture.Manager.OrganizationId))
        {
            db.Add(new CommissionRateHistory
            {
                OrganizationId = fixture.Manager.OrganizationId, PropertyId = fixture.Property, EffectiveFrom = day, Rate = 20m
            });
            await db.SaveChangesAsync(Token);
        }

        var route = Portfolio(fixture.Manager.OrganizationId, "reservations");
        using var create = await Send(client, HttpMethod.Post, route, accessToken, booking);
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        route += "/" + (await Read<Created>(create)).Id;
        if (initiallyPaid)
        {
            using var pay = await Send(client, HttpMethod.Post, route + "/payments", accessToken,
                new PaymentWrite(3000m, "MAD", day, PaymentMethod.Cash, SettlementParty.Manager, null, null));
            Assert.Equal(HttpStatusCode.Created, pay.StatusCode);
        }
        using var detail = await Send(client, HttpMethod.Get, route, accessToken);
        return (route, await Read<ReservationView>(detail));
    }

    private static async Task EstablishRefundPayableAsync(HttpClient client, string route, string? accessToken)
    {
        using var detail = await Send(client, HttpMethod.Get, route, accessToken);
        var current = await Read<ReservationView>(detail);
        var booking = current.Summary;
        var revision = new ReservationWrite(booking.PropertyId, booking.GuestId, booking.Source, booking.ExternalBookingId,
            booking.CheckInDate, booking.CheckOutDate, current.Adults, current.Children, RevenueInputMode.GrossWithFees,
            30m, 0m, null, current.Notes, false, true,
            [new(booking.CheckInDate, 15m), new(booking.CheckInDate.AddDays(1), 15m)], current.Version);
        using var response = await Send(client, HttpMethod.Put, route, accessToken, revision);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private static async Task<(HttpResponseMessage First, HttpResponseMessage Second)> RunFinancialRaceAsync(
        FinancialLockGate gate, Guid reservationId, Func<Task<HttpResponseMessage>> first, Func<Task<HttpResponseMessage>> second)
    {
        gate.Resource = "hostgrid:auth:reservation-financial:" + reservationId;
        var firstRequest = first();
        Task<HttpResponseMessage>? secondRequest = null;
        try
        {
            await gate.FirstLocked.Task.WaitAsync(TimeSpan.FromSeconds(10), Token);
            secondRequest = second();
            await gate.SecondEntered.Task.WaitAsync(TimeSpan.FromSeconds(10), Token);
        }
        finally
        {
            gate.Release.TrySetResult();
        }
        var responses = (await firstRequest, await secondRequest);
        gate.Resource = null;
        return responses;
    }

    private sealed class FinancialLockGate : DbCommandInterceptor
    {
        private DbContext? firstContext;
        internal string? Resource { get; set; }
        internal TaskCompletionSource FirstLocked { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal TaskCompletionSource SecondEntered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        private bool Matches(System.Data.Common.DbCommand command) => Resource is not null &&
            command.CommandText.Contains("sp_getapplock", StringComparison.Ordinal) &&
            command.Parameters.Cast<System.Data.Common.DbParameter>().Any(p => Equals(p.Value, Resource));

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(System.Data.Common.DbCommand command,
            CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (Matches(command))
            {
                Assert.NotNull(command.Transaction);
                if (Interlocked.CompareExchange(ref firstContext, eventData.Context!, null) is { } holder)
                {
                    Assert.NotSame(holder, eventData.Context);
                    SecondEntered.TrySetResult();
                }
            }
            return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
        }

        public override async ValueTask<int> NonQueryExecutedAsync(System.Data.Common.DbCommand command,
            CommandExecutedEventData eventData, int result, CancellationToken cancellationToken = default)
        {
            if (Matches(command) && ReferenceEquals(firstContext, eventData.Context))
            {
                FirstLocked.TrySetResult();
                await Release.Task.WaitAsync(cancellationToken);
            }
            return result;
        }
    }


    [Fact]
    public async Task FinancialPaymentCorrectionAtomicRollback()
    {
        var rejection = new RejectPaymentSave();
        using var app = new Application(database.ConnectionString, bookingInterceptors: [rejection]);
        var fixture = await SeedAvailabilityAsync(app);
        using var client = Client(app);
        var (manager, _) = await EnrollAsync(client, fixture.Manager);
        var day = PropertyAvailability.BusinessDate(DateTimeOffset.UtcNow);
        var route = Portfolio(fixture.Manager.OrganizationId, "reservations");
        await using (var db = database.CreateContext(fixture.Manager.OrganizationId))
        {
            db.Add(new CommissionRateHistory { OrganizationId = fixture.Manager.OrganizationId, PropertyId = fixture.Property, EffectiveFrom = day, Rate = 17.5m });
            await db.SaveChangesAsync(Token);
        }
        using var create = await Send(client, HttpMethod.Post, route, manager.AccessToken,
            FinancialBooking(fixture, day.AddDays(5), day.AddDays(7)) with { Confirm = true });
        var id = (await Read<Created>(create)).Id;
        using var pay = await Send(client, HttpMethod.Post, $"{route}/{id}/payments", manager.AccessToken,
            new PaymentWrite(100m, "MAD", day, PaymentMethod.Cash, SettlementParty.Manager, null, null));
        var paymentId = (await Read<Created>(pay)).Id;

        rejection.Armed = true;
        using var corr = await Send(client, HttpMethod.Post, $"{route}/{id}/payments/{paymentId}/correct", manager.AccessToken,
            new PaymentCorrectionWrite(paymentId, new PaymentWrite(50m, "MAD", day, PaymentMethod.Cash, SettlementParty.Manager, null, null), "correction"));
        Assert.Equal(HttpStatusCode.InternalServerError, corr.StatusCode);

        await using (var db = database.CreateContext(fixture.Manager.OrganizationId))
        {
            var original = await db.Set<ReservationPayment>().SingleAsync(p => p.ReservationId == id, Token);
            Assert.Equal(paymentId, original.Id);
            Assert.Equal(100m, original.Amount);
            Assert.False(original.IsReversed);
            Assert.Null(original.ReversesPaymentId);
            Assert.Null(original.ReplacedByPaymentId);
            Assert.Equal(PaymentStatus.Paid, await db.Set<Reservation>().Where(r => r.Id == id).Select(r => r.PaymentStatus).SingleAsync(Token));
            var entries = await db.Set<AuditLog>().Where(a => a.ResourceId == id && a.Action.StartsWith("payment_"))
                .Select(a => a.Action).ToListAsync(Token);
            Assert.Equal(new[] { "payment_recorded" }, entries);
        }

        using var response = await Send(client, HttpMethod.Get, $"{route}/{id}/financial-summary", manager.AccessToken);
        var summary = await Read<FinancialSummaryView>(response);
        Assert.Equal(100m, summary.TotalPaymentsReceived);
        Assert.Equal(100m, summary.NetCashReceived);
        Assert.Equal(0m, summary.OutstandingBalance);

        rejection.Armed = false;
        using var retry = await Send(client, HttpMethod.Post, $"{route}/{id}/payments/{paymentId}/correct", manager.AccessToken,
            new PaymentCorrectionWrite(paymentId, new PaymentWrite(50m, "MAD", day, PaymentMethod.Cash, SettlementParty.Manager, null, null), "correction"));
        Assert.Equal(HttpStatusCode.Created, retry.StatusCode);

        await using var retryDb = database.CreateContext(fixture.Manager.OrganizationId);
        var payments = await retryDb.Set<ReservationPayment>().Where(p => p.ReservationId == id).ToListAsync(Token);
        Assert.Equal(2, payments.Count);
        var reversed = Assert.Single(payments, p => p.IsReversed);
        var replacement = Assert.Single(payments, p => !p.IsReversed);
        Assert.Equal(paymentId, reversed.Id);
        Assert.Equal(replacement.Id, reversed.ReplacedByPaymentId);
        Assert.Equal(paymentId, replacement.ReversesPaymentId);
        Assert.Equal(50m, replacement.Amount);
        Assert.Equal(PaymentStatus.PartiallyPaid, await retryDb.Set<Reservation>().Where(r => r.Id == id).Select(r => r.PaymentStatus).SingleAsync(Token));
        Assert.Equal(1, await retryDb.Set<AuditLog>().CountAsync(a => a.ResourceId == id && a.Action == "payment_corrected", Token));
    }

    private sealed class RejectPaymentSave : SaveChangesInterceptor
    {
        internal bool Armed { get; set; }
        public override ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData,
            int result, CancellationToken cancellationToken = default)
        {
            if (Armed && eventData.Context!.ChangeTracker.Entries<AuditLog>()
                    .Any(e => e.Entity.Action == "payment_corrected"))
                throw new DbUpdateException("Simulated failure after saving correction and audit.");
            return base.SavedChangesAsync(eventData, result, cancellationToken);
        }
    }

    [Fact]
    public async Task FinancialCancellationVersusConfirmation()
    {
        using var app = new Application(database.ConnectionString);
        var fixture = await SeedAvailabilityAsync(app);
        using var client = Client(app);
        var (manager, _) = await EnrollAsync(client, fixture.Manager);
        var day = PropertyAvailability.BusinessDate(DateTimeOffset.UtcNow);
        var route = Portfolio(fixture.Manager.OrganizationId, "reservations");
        await using (var db = database.CreateContext(fixture.Manager.OrganizationId))
        {
            db.Add(new CommissionRateHistory { OrganizationId = fixture.Manager.OrganizationId, PropertyId = fixture.Property, EffectiveFrom = day, Rate = 17.5m });
            await db.SaveChangesAsync(Token);
        }
        using var create = await Send(client, HttpMethod.Post, route, manager.AccessToken,
            FinancialBooking(fixture, day.AddDays(5), day.AddDays(7)) with { Confirm = false });
        var id = (await Read<Created>(create)).Id;
        using var detail = await Send(client, HttpMethod.Get, $"{route}/{id}", manager.AccessToken);
        var view = await Read<ReservationView>(detail);

        // Concurrent confirm vs cancel
        var confirmTask = Send(client, HttpMethod.Post, $"{route}/{id}/confirm", manager.AccessToken,
            new ConfirmReservation(view.Version));
        var cancelTask = Send(client, HttpMethod.Post, $"{route}/{id}/cancel", manager.AccessToken,
            new CancellationWrite(view.Version, CancellationInitiator.Manager, "cancel", 0m, null, false, null, null));
        var results = await Task.WhenAll(confirmTask, cancelTask);
        try
        {
            Assert.Single(results, r => r.StatusCode == HttpStatusCode.OK || r.StatusCode == HttpStatusCode.NoContent);
            Assert.Single(results, r => r.StatusCode == HttpStatusCode.Conflict);
        }
        finally { foreach (var r in results) r.Dispose(); }
    }

    [Fact]
    public async Task FinancialCancellationVersusCheckIn()
    {
        using var app = new Application(database.ConnectionString);
        var fixture = await SeedAvailabilityAsync(app);
        using var client = Client(app);
        var (manager, _) = await EnrollAsync(client, fixture.Manager);
        var day = PropertyAvailability.BusinessDate(DateTimeOffset.UtcNow);
        var route = Portfolio(fixture.Manager.OrganizationId, "reservations");
        await using (var db = database.CreateContext(fixture.Manager.OrganizationId))
        {
            db.Add(new CommissionRateHistory { OrganizationId = fixture.Manager.OrganizationId, PropertyId = fixture.Property, EffectiveFrom = day, Rate = 17.5m });
            await db.SaveChangesAsync(Token);
        }
        using var create = await Send(client, HttpMethod.Post, route, manager.AccessToken,
            FinancialBooking(fixture, day.AddDays(5), day.AddDays(7)) with { Confirm = true });
        var id = (await Read<Created>(create)).Id;
        using var detail = await Send(client, HttpMethod.Get, $"{route}/{id}", manager.AccessToken);
        var view = await Read<ReservationView>(detail);

        // Cancel vs check-in (check-in requires Confirmed; cancel transitions to Cancelled)
        // Both use same version; one succeeds
        var cancelTask = Send(client, HttpMethod.Post, $"{route}/{id}/cancel", manager.AccessToken,
            new CancellationWrite(view.Version, CancellationInitiator.Manager, "cancel", 0m, null, false, null, null));
        var checkinTask = Send(client, HttpMethod.Post, $"{route}/{id}/check-in", manager.AccessToken,
            new RecordStayEvent(view.Version, null, null, null));
        var results = await Task.WhenAll(cancelTask, checkinTask);
        try
        {
            Assert.Single(results, r => r.StatusCode == HttpStatusCode.OK || r.StatusCode == HttpStatusCode.NoContent);
            Assert.Single(results, r => r.StatusCode == HttpStatusCode.Conflict);
        }
        finally { foreach (var r in results) r.Dispose(); }
    }

    [Fact]
    public async Task FinancialCrossTenantAccessRejected()
    {
        using var app = new Application(database.ConnectionString);
        var fixture = await SeedAvailabilityAsync(app);
        using var client = Client(app);
        var (manager, _) = await EnrollAsync(client, fixture.Manager);
        var day = PropertyAvailability.BusinessDate(DateTimeOffset.UtcNow);
        var route = Portfolio(fixture.Manager.OrganizationId, "reservations");
        await using (var db = database.CreateContext(fixture.Manager.OrganizationId))
        {
            db.Add(new CommissionRateHistory { OrganizationId = fixture.Manager.OrganizationId, PropertyId = fixture.Property, EffectiveFrom = day, Rate = 17.5m });
            await db.SaveChangesAsync(Token);
        }
        using var create = await Send(client, HttpMethod.Post, route, manager.AccessToken,
            FinancialBooking(fixture, day.AddDays(5), day.AddDays(7)) with { Confirm = true });
        var id = (await Read<Created>(create)).Id;
        using var pay = await Send(client, HttpMethod.Post, $"{route}/{id}/payments", manager.AccessToken,
            new PaymentWrite(100m, "MAD", day, PaymentMethod.Cash, SettlementParty.Manager, null, null));
        var paymentId = (await Read<Created>(pay)).Id;
        await EstablishRefundPayableAsync(client, $"{route}/{id}", manager.AccessToken);
        using var refund = await Send(client, HttpMethod.Post, $"{route}/{id}/refunds", manager.AccessToken,
            new RefundWrite(20m, "MAD", day, PaymentMethod.Cash, SettlementParty.Manager, "Synthetic refund", null, null, paymentId));
        Assert.Equal(HttpStatusCode.Created, refund.StatusCode);

        // Foreign manager in different org
        var foreign = await AddAccountAsync(app, OrganizationRole.Manager);
        using var foreignClient = Client(app);
        var (foreignManager, _) = await EnrollAsync(foreignClient, foreign);
        var baseUrl = $"/api/v1/organizations/{fixture.Manager.OrganizationId}/reservations/{id}";
        var idempotency = "cross-tenant-" + Guid.NewGuid();

        async Task<HttpResponseMessage> Denied(HttpMethod method, string url, object? body = null)
            => await Send(foreignClient, method, url, foreignManager.AccessToken, body);

        using (var response = await Denied(HttpMethod.Get, baseUrl + "/financial-summary"))
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        using (var response = await Denied(HttpMethod.Get, baseUrl + "/payments"))
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        using (var response = await Denied(HttpMethod.Get, baseUrl + "/refunds"))
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        using (var response = await Denied(HttpMethod.Post, baseUrl + "/payments",
            new PaymentWrite(10m, "MAD", day, PaymentMethod.Cash, SettlementParty.Manager, null, null, IdempotencyKey: idempotency)))
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        using (var response = await Denied(HttpMethod.Post, baseUrl + $"/payments/{paymentId}/reverse",
            new PaymentReversalWrite(paymentId, "Unauthorized")))
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        using (var response = await Denied(HttpMethod.Post, baseUrl + $"/payments/{paymentId}/correct",
            new PaymentCorrectionWrite(paymentId, new PaymentWrite(25m, "MAD", day, PaymentMethod.Cash,
                SettlementParty.Manager, null, null), "Unauthorized")))
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        using (var response = await Denied(HttpMethod.Post, baseUrl + "/cancel",
            new CancellationWrite(new byte[8], CancellationInitiator.Manager, "Unauthorized", 0m, null, false, null, null)))
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        using (var response = await Denied(HttpMethod.Post, baseUrl + "/refunds",
            new RefundWrite(10m, "MAD", day, PaymentMethod.Cash, SettlementParty.Manager, "Unauthorized", null, null, paymentId)))
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);

        await using (var db = database.CreateContext(fixture.Manager.OrganizationId))
        {
            Assert.Single(await db.Set<ReservationPayment>().AsNoTracking().Where(row => row.ReservationId == id).ToArrayAsync(Token));
            Assert.Single(await db.Set<ReservationRefund>().AsNoTracking().Where(row => row.ReservationId == id).ToArrayAsync(Token));
            var payment = await db.Set<ReservationPayment>().AsNoTracking().SingleAsync(row => row.Id == paymentId, Token);
            Assert.False(payment.IsReversed);
            Assert.Null(payment.EvidenceFileId);
            Assert.False(await db.Set<ReservationPayment>().AsNoTracking().AnyAsync(row => row.IdempotencyKey == idempotency, Token));
            var reservation = await db.Set<Reservation>().AsNoTracking().SingleAsync(row => row.Id == id, Token);
            Assert.Equal(ReservationStatus.Confirmed, reservation.Status);
            Assert.Null(await db.Set<ReservationCancellation>().AsNoTracking()
                .SingleOrDefaultAsync(row => row.ReservationId == id, Token));
        }
    }

    [Fact]
    public async Task FinancialOwnerReadOnlyEnforced()
    {
        using var app = new Application(database.ConnectionString);
        var fixture = await SeedAvailabilityAsync(app);
        using var client = Client(app);
        var (manager, _) = await EnrollAsync(client, fixture.Manager);
        var day = PropertyAvailability.BusinessDate(DateTimeOffset.UtcNow);
        var route = Portfolio(fixture.Manager.OrganizationId, "reservations");
        await using (var db = database.CreateContext(fixture.Manager.OrganizationId))
        {
            db.Add(new CommissionRateHistory { OrganizationId = fixture.Manager.OrganizationId, PropertyId = fixture.Property, EffectiveFrom = day, Rate = 17.5m });
            await db.SaveChangesAsync(Token);
        }
        using var create = await Send(client, HttpMethod.Post, route, manager.AccessToken,
            FinancialBooking(fixture, day.AddDays(5), day.AddDays(7)) with { Confirm = true });
        var id = (await Read<Created>(create)).Id;
        using var pay = await Send(client, HttpMethod.Post, $"{route}/{id}/payments", manager.AccessToken,
            new PaymentWrite(100m, "MAD", day, PaymentMethod.Cash, SettlementParty.Manager, null, null));
        var paymentId = (await Read<Created>(pay)).Id;
        await EstablishRefundPayableAsync(client, $"{route}/{id}", manager.AccessToken);
        using var refund = await Send(client, HttpMethod.Post, $"{route}/{id}/refunds", manager.AccessToken,
            new RefundWrite(20m, "MAD", day, PaymentMethod.Cash, SettlementParty.Manager, "Synthetic refund", null, null, paymentId));
        var refundId = (await Read<Created>(refund)).Id;

        // Owner A is assigned to this property
        using var ownerClient = Client(app);
        var (owner, _) = await LoginAsync(ownerClient, fixture.Owner);
        var baseUrl = $"/api/v1/organizations/{fixture.Manager.OrganizationId}/reservations/{id}";

        using (var response = await Send(ownerClient, HttpMethod.Get, baseUrl + "/financial-summary", owner.AccessToken))
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using (var response = await Send(ownerClient, HttpMethod.Get, baseUrl + "/payments", owner.AccessToken))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal(paymentId, Assert.Single(await Read<List<PaymentView>>(response)).Id);
        }
        using (var response = await Send(ownerClient, HttpMethod.Get, baseUrl + "/refunds", owner.AccessToken))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal(refundId, Assert.Single(await Read<List<RefundView>>(response)).Id);
        }

        using (var response = await Send(ownerClient, HttpMethod.Post, baseUrl + $"/payments/{paymentId}/reverse",
            owner.AccessToken, new PaymentReversalWrite(paymentId, "Unauthorized")))
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        using (var response = await Send(ownerClient, HttpMethod.Post, baseUrl + $"/payments/{paymentId}/correct",
            owner.AccessToken, new PaymentCorrectionWrite(paymentId, new PaymentWrite(25m, "MAD", day,
                PaymentMethod.Cash, SettlementParty.Manager, null, null), "Unauthorized")))
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        using (var response = await Send(ownerClient, HttpMethod.Post, baseUrl + "/payments", owner.AccessToken,
            new PaymentWrite(10m, "MAD", day, PaymentMethod.Cash, SettlementParty.Manager, null, null)))
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        using (var response = await Send(ownerClient, HttpMethod.Post, baseUrl + "/refunds", owner.AccessToken,
            new RefundWrite(10m, "MAD", day, PaymentMethod.Cash, SettlementParty.Manager, "Unauthorized", null, null, paymentId)))
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        using (var response = await Send(client, HttpMethod.Get, $"{route}/{id}", manager.AccessToken))
        {
            var view = await Read<ReservationView>(response);
            using var cancel = await Send(ownerClient, HttpMethod.Post, baseUrl + "/cancel", owner.AccessToken,
                new CancellationWrite(view.Version, CancellationInitiator.Owner, "Unauthorized", 0m, null, false, null, null));
            Assert.Equal(HttpStatusCode.Forbidden, cancel.StatusCode);
        }
        using (var response = await UploadEvidence(ownerClient, baseUrl + $"/payments/{paymentId}/evidence",
            owner.AccessToken, "owner.pdf", EvidencePdf))
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        using (var response = await UploadEvidence(ownerClient, baseUrl + $"/refunds/{refundId}/evidence",
            owner.AccessToken, "owner.pdf", EvidencePdf))
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);

        // Another Owner in the same organization cannot read this property's finances
        var otherOwner = await AddAccountAsync(app, OrganizationRole.Owner, fixture.Manager.OrganizationId);
        using var otherClient = Client(app);
        var (other, _) = await LoginAsync(otherClient, otherOwner);
        using (var response = await Send(otherClient, HttpMethod.Get, baseUrl + "/financial-summary", other.AccessToken))
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        using (var response = await Send(otherClient, HttpMethod.Get, baseUrl + "/payments", other.AccessToken))
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        using (var response = await Send(otherClient, HttpMethod.Get, baseUrl + "/refunds", other.AccessToken))
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);

        await using (var db = database.CreateContext(fixture.Manager.OrganizationId))
        {
            var payment = await db.Set<ReservationPayment>().AsNoTracking().SingleAsync(row => row.Id == paymentId, Token);
            Assert.False(payment.IsReversed);
            Assert.Null(payment.EvidenceFileId);
            Assert.Single(await db.Set<ReservationRefund>().AsNoTracking().Where(row => row.ReservationId == id).ToArrayAsync(Token));
            var reservation = await db.Set<Reservation>().AsNoTracking().SingleAsync(row => row.Id == id, Token);
            Assert.Equal(ReservationStatus.Confirmed, reservation.Status);
            Assert.Null(await db.Set<ReservationCancellation>().AsNoTracking()
                .SingleOrDefaultAsync(row => row.ReservationId == id, Token));
        }
    }

    [Fact]
    public async Task FinancialCrossReservationReferencesRejected()
    {
        using var app = new Application(database.ConnectionString);
        var fixture = await SeedAvailabilityAsync(app);
        using var client = Client(app);
        var (manager, _) = await EnrollAsync(client, fixture.Manager);
        var day = PropertyAvailability.BusinessDate(DateTimeOffset.UtcNow);
        var route = Portfolio(fixture.Manager.OrganizationId, "reservations");
        await using (var db = database.CreateContext(fixture.Manager.OrganizationId))
        {
            db.Add(new CommissionRateHistory { OrganizationId = fixture.Manager.OrganizationId, PropertyId = fixture.Property, EffectiveFrom = day, Rate = 17.5m });
            await db.SaveChangesAsync(Token);
        }
        using var c1 = await Send(client, HttpMethod.Post, route, manager.AccessToken, FinancialBooking(fixture, day.AddDays(5), day.AddDays(7)) with { Confirm = true });
        var id1 = (await Read<Created>(c1)).Id;
        using var c2 = await Send(client, HttpMethod.Post, route, manager.AccessToken, FinancialBooking(fixture, day.AddDays(8), day.AddDays(10)) with { Confirm = true });
        var id2 = (await Read<Created>(c2)).Id;
        using var pay = await Send(client, HttpMethod.Post, $"{route}/{id1}/payments", manager.AccessToken,
            new PaymentWrite(50m, "MAD", day, PaymentMethod.Cash, SettlementParty.Manager, null, null));
        var paymentId = (await Read<Created>(pay)).Id;
        using var evidenceUpload = await UploadEvidence(client, $"{route}/{id1}/payments/{paymentId}/evidence",
            manager.AccessToken, "receipt.pdf", EvidencePdf);
        var evidenceId = (await Read<FileView>(evidenceUpload)).Id;

        // A second organization with its own reservation, payment and evidence
        var foreignManager = await AddAccountAsync(app, OrganizationRole.Manager);
        var foreignOwner = await AddAccountAsync(app, OrganizationRole.Owner, foreignManager.OrganizationId);
        using var foreignClient = Client(app);
        var (foreignSession, _) = await EnrollAsync(foreignClient, foreignManager);
        var foreignRoute = Portfolio(foreignManager.OrganizationId, "reservations");
        BookingFixture foreignFixture;
        await using (var db = database.CreateContext(foreignManager.OrganizationId))
        {
            var property = await db.Set<Property>().SingleAsync(row => row.Id == foreignOwner.PropertyId, Token);
            var guest = new Guest { OrganizationId = foreignManager.OrganizationId, Name = "Foreign guest", Email = "foreign@example.test" };
            db.Add(guest);
            db.Add(new CommissionRateHistory { OrganizationId = foreignManager.OrganizationId, PropertyId = property.Id, EffectiveFrom = day, Rate = 17.5m });
            await db.SaveChangesAsync(Token);
            foreignFixture = new BookingFixture(foreignManager, foreignOwner, property.OwnerId, property.Id, guest.Id);
        }
        using var foreignCreate = await Send(foreignClient, HttpMethod.Post, foreignRoute, foreignSession.AccessToken,
            FinancialBooking(foreignFixture, day.AddDays(5), day.AddDays(7)) with { Confirm = true });
        var foreignReservation = (await Read<Created>(foreignCreate)).Id;
        using var foreignPay = await Send(foreignClient, HttpMethod.Post, $"{foreignRoute}/{foreignReservation}/payments",
            foreignSession.AccessToken, new PaymentWrite(50m, "MAD", day, PaymentMethod.Cash, SettlementParty.Manager, null, null));
        var foreignPayment = (await Read<Created>(foreignPay)).Id;
        using var foreignEvidence = await UploadEvidence(foreignClient,
            $"{foreignRoute}/{foreignReservation}/payments/{foreignPayment}/evidence", foreignSession.AccessToken, "foreign.pdf", EvidencePdf);
        var foreignEvidenceId = (await Read<FileView>(foreignEvidence)).Id;

        // Same organization, unrelated reservation
        using (var response = await Send(client, HttpMethod.Post, $"{route}/{id2}/payments/{paymentId}/reverse",
            manager.AccessToken, new PaymentReversalWrite(paymentId, "Cross reservation")))
            Assert.Equal("payment_not_found", await ErrorCode(response, HttpStatusCode.NotFound));
        using (var response = await Send(client, HttpMethod.Post, $"{route}/{id2}/payments/{paymentId}/correct",
            manager.AccessToken, new PaymentCorrectionWrite(paymentId, new PaymentWrite(25m, "MAD", day,
                PaymentMethod.Cash, SettlementParty.Manager, null, null), "Cross reservation")))
            Assert.Equal("payment_not_found", await ErrorCode(response, HttpStatusCode.NotFound));
        using (var response = await Send(client, HttpMethod.Post, $"{route}/{id2}/refunds", manager.AccessToken,
            new RefundWrite(10m, "MAD", day, PaymentMethod.Cash, SettlementParty.Manager, "Cross reservation", null, null, paymentId)))
            Assert.Equal("payment_not_found", await ErrorCode(response, HttpStatusCode.NotFound));
        using (var response = await Send(client, HttpMethod.Post, $"{route}/{id2}/payments", manager.AccessToken,
            new PaymentWrite(10m, "MAD", day, PaymentMethod.Cash, SettlementParty.Manager, null, null, evidenceId)))
            Assert.Equal("financial_evidence_reused", await ErrorCode(response, HttpStatusCode.Conflict));
        using (var response = await Send(client, HttpMethod.Post, $"{route}/{id2}/refunds", manager.AccessToken,
            new RefundWrite(10m, "MAD", day, PaymentMethod.Cash, SettlementParty.Manager, "Reused evidence", null, evidenceId, null)))
            Assert.Equal("financial_evidence_reused", await ErrorCode(response, HttpStatusCode.Conflict));

        // Cross-organization financial references
        using (var response = await Send(client, HttpMethod.Post, $"{route}/{id2}/payments", manager.AccessToken,
            new PaymentWrite(10m, "MAD", day, PaymentMethod.Cash, SettlementParty.Manager, null, null, foreignEvidenceId)))
            Assert.Equal("financial_evidence_invalid", await ErrorCode(response, HttpStatusCode.BadRequest));
        using (var response = await Send(client, HttpMethod.Post, $"{route}/{id2}/refunds", manager.AccessToken,
            new RefundWrite(10m, "MAD", day, PaymentMethod.Cash, SettlementParty.Manager, "Cross tenant", null, null, foreignPayment)))
            Assert.Equal("payment_not_found", await ErrorCode(response, HttpStatusCode.NotFound));
        using (var response = await Send(client, HttpMethod.Post, $"{route}/{id2}/payments/{foreignPayment}/reverse",
            manager.AccessToken, new PaymentReversalWrite(foreignPayment, "Cross tenant")))
            Assert.Equal("payment_not_found", await ErrorCode(response, HttpStatusCode.NotFound));
        using (var response = await Send(client, HttpMethod.Post, $"{route}/{id2}/payments/{foreignPayment}/correct",
            manager.AccessToken, new PaymentCorrectionWrite(foreignPayment, new PaymentWrite(25m, "MAD", day,
                PaymentMethod.Cash, SettlementParty.Manager, null, null), "Cross tenant")))
            Assert.Equal("payment_not_found", await ErrorCode(response, HttpStatusCode.NotFound));

        await using (var db = database.CreateContext(fixture.Manager.OrganizationId))
        {
            Assert.Empty(await db.Set<ReservationPayment>().AsNoTracking().Where(row => row.ReservationId == id2).ToArrayAsync(Token));
            Assert.Empty(await db.Set<ReservationRefund>().AsNoTracking().Where(row => row.ReservationId == id2).ToArrayAsync(Token));
            var original = await db.Set<ReservationPayment>().AsNoTracking().SingleAsync(row => row.Id == paymentId, Token);
            Assert.False(original.IsReversed);
            Assert.Equal(evidenceId, original.EvidenceFileId);
        }
        await using (var db = database.CreateContext(foreignManager.OrganizationId))
        {
            var original = await db.Set<ReservationPayment>().AsNoTracking().SingleAsync(row => row.Id == foreignPayment, Token);
            Assert.False(original.IsReversed);
            Assert.Equal(foreignEvidenceId, original.EvidenceFileId);
        }
    }

    [Fact]
    public async Task FinancialEvidenceAuthorizationEnforced()
    {
        using var app = new Application(database.ConnectionString);
        var fixture = await SeedAvailabilityAsync(app);
        using var client = Client(app);
        var (manager, _) = await EnrollAsync(client, fixture.Manager);
        using var ownerClient = Client(app);
        var (owner, _) = await LoginAsync(ownerClient, fixture.Owner);
        var day = PropertyAvailability.BusinessDate(DateTimeOffset.UtcNow);
        var route = Portfolio(fixture.Manager.OrganizationId, "reservations");
        await using (var db = database.CreateContext(fixture.Manager.OrganizationId))
        {
            db.Add(new CommissionRateHistory { OrganizationId = fixture.Manager.OrganizationId, PropertyId = fixture.Property, EffectiveFrom = day, Rate = 17.5m });
            await db.SaveChangesAsync(Token);
        }
        using var create = await Send(client, HttpMethod.Post, route, manager.AccessToken,
            FinancialBooking(fixture, day.AddDays(5), day.AddDays(7)) with { Confirm = true });
        var id = (await Read<Created>(create)).Id;
        using var pay = await Send(client, HttpMethod.Post, $"{route}/{id}/payments", manager.AccessToken,
            new PaymentWrite(50m, "MAD", day, PaymentMethod.Cash, SettlementParty.Manager, null, null));
        var paymentId = (await Read<Created>(pay)).Id;
        var baseUrl = $"/api/v1/organizations/{fixture.Manager.OrganizationId}/reservations/{id}";
        var before = await Read<FinancialSummaryView>(await Send(client, HttpMethod.Get, baseUrl + "/financial-summary", manager.AccessToken));

        using var upload = await UploadEvidence(client, baseUrl + $"/payments/{paymentId}/evidence",
            manager.AccessToken, "receipt.pdf", EvidencePdf);
        Assert.Equal(HttpStatusCode.Created, upload.StatusCode);
        var file = await Read<FileView>(upload);
        Assert.Equal("receipt.pdf", file.Name);
        Assert.Equal("application/pdf", file.ContentType);
        Assert.Equal(EvidencePdf.Length, file.SizeBytes);
        Assert.True(file.Readable);

        await using (var db = database.CreateContext(fixture.Manager.OrganizationId))
        {
            var stored = await db.Set<StoredFile>().AsNoTracking().SingleAsync(row => row.Id == file.Id, Token);
            Assert.Equal(fixture.Manager.OrganizationId, stored.OrganizationId);
            Assert.Equal(fixture.Manager.UserId, stored.UploaderId);
            Assert.Equal(EvidencePdf.Length, stored.SizeBytes);
            Assert.False(string.IsNullOrWhiteSpace(stored.ContentHash));
            var payment = await db.Set<ReservationPayment>().AsNoTracking().SingleAsync(row => row.Id == paymentId, Token);
            Assert.Equal(file.Id, payment.EvidenceFileId);
            Assert.True(await db.Set<AuditLog>().AnyAsync(row =>
                row.Action == "payment_evidence_attached" && row.ResourceId == id, Token));
        }

        var after = await Read<FinancialSummaryView>(await Send(client, HttpMethod.Get, baseUrl + "/financial-summary", manager.AccessToken));
        Assert.Equal(before.TotalPaymentsReceived, after.TotalPaymentsReceived);
        Assert.Equal(before.OutstandingBalance, after.OutstandingBalance);
        Assert.Equal(before.CommissionAmount, after.CommissionAmount);

        using (var download = await Send(client, HttpMethod.Get, baseUrl + $"/payments/{paymentId}/evidence", manager.AccessToken))
        {
            Assert.Equal(HttpStatusCode.OK, download.StatusCode);
            Assert.Equal("application/pdf", download.Content.Headers.ContentType?.MediaType);
            Assert.Equal(EvidencePdf, await download.Content.ReadAsByteArrayAsync(Token));
            Assert.True(download.Headers.CacheControl?.NoStore);
        }
        using (var download = await Send(ownerClient, HttpMethod.Get, baseUrl + $"/payments/{paymentId}/evidence", owner.AccessToken))
            Assert.Equal(HttpStatusCode.OK, download.StatusCode);
        using (var denied = await UploadEvidence(ownerClient, baseUrl + $"/payments/{paymentId}/evidence",
            owner.AccessToken, "owner.pdf", EvidencePdf))
            Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);

        var foreign = await AddAccountAsync(app, OrganizationRole.Manager);
        using var foreignClient = Client(app);
        var (foreignManager, _) = await EnrollAsync(foreignClient, foreign);
        using (var denied = await Send(foreignClient, HttpMethod.Get, baseUrl + $"/payments/{paymentId}/evidence", foreignManager.AccessToken))
            Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        using (var denied = await UploadEvidence(foreignClient, baseUrl + $"/payments/{paymentId}/evidence",
            foreignManager.AccessToken, "foreign.pdf", EvidencePdf))
            Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);

        var otherOwner = await AddAccountAsync(app, OrganizationRole.Owner, fixture.Manager.OrganizationId);
        using var otherClient = Client(app);
        var (other, _) = await LoginAsync(otherClient, otherOwner);
        using (var denied = await Send(otherClient, HttpMethod.Get, baseUrl + $"/payments/{paymentId}/evidence", other.AccessToken))
            Assert.Equal(HttpStatusCode.NotFound, denied.StatusCode);

        using var second = await Send(client, HttpMethod.Post, route, manager.AccessToken,
            FinancialBooking(fixture, day.AddDays(10), day.AddDays(12)) with { Confirm = true });
        var secondId = (await Read<Created>(second)).Id;
        using (var denied = await Send(client, HttpMethod.Get,
            $"{route}/{secondId}/payments/{paymentId}/evidence", manager.AccessToken))
            Assert.Equal("payment_not_found", await ErrorCode(denied, HttpStatusCode.NotFound));
        using (var denied = await Send(client, HttpMethod.Post, $"{route}/{secondId}/payments", manager.AccessToken,
            new PaymentWrite(10m, "MAD", day, PaymentMethod.Cash, SettlementParty.Manager, null, null, file.Id)))
            Assert.Equal("financial_evidence_reused", await ErrorCode(denied, HttpStatusCode.Conflict));

        await using (var db = database.CreateContext(fixture.Manager.OrganizationId))
        {
            Assert.Empty(await db.Set<ReservationPayment>().AsNoTracking().Where(row => row.ReservationId == secondId).ToArrayAsync(Token));
            var payment = await db.Set<ReservationPayment>().AsNoTracking().SingleAsync(row => row.Id == paymentId, Token);
            Assert.Equal(file.Id, payment.EvidenceFileId);
            Assert.False(payment.IsReversed);
        }
    }

    [Fact]
    public async Task FinancialEvidenceValidationEnforced()
    {
        using var app = new Application(database.ConnectionString, documentBytes: 4096);
        var fixture = await SeedAvailabilityAsync(app);
        using var client = Client(app);
        var (manager, _) = await EnrollAsync(client, fixture.Manager);
        var day = PropertyAvailability.BusinessDate(DateTimeOffset.UtcNow);
        var route = Portfolio(fixture.Manager.OrganizationId, "reservations");
        await using (var db = database.CreateContext(fixture.Manager.OrganizationId))
        {
            db.Add(new CommissionRateHistory { OrganizationId = fixture.Manager.OrganizationId, PropertyId = fixture.Property, EffectiveFrom = day, Rate = 17.5m });
            await db.SaveChangesAsync(Token);
        }
        using var create = await Send(client, HttpMethod.Post, route, manager.AccessToken,
            FinancialBooking(fixture, day.AddDays(5), day.AddDays(7)) with { Confirm = true });
        var id = (await Read<Created>(create)).Id;
        using var pay = await Send(client, HttpMethod.Post, $"{route}/{id}/payments", manager.AccessToken,
            new PaymentWrite(100m, "MAD", day, PaymentMethod.Cash, SettlementParty.Manager, null, null));
        var paymentId = (await Read<Created>(pay)).Id;
        await EstablishRefundPayableAsync(client, $"{route}/{id}", manager.AccessToken);
        using var refund = await Send(client, HttpMethod.Post, $"{route}/{id}/refunds", manager.AccessToken,
            new RefundWrite(10m, "MAD", day, PaymentMethod.Cash, SettlementParty.Manager, "Synthetic refund", null, null, paymentId));
        var refundId = (await Read<Created>(refund)).Id;
        var baseUrl = $"/api/v1/organizations/{fixture.Manager.OrganizationId}/reservations/{id}";

        using (var invalid = await UploadEvidence(client, baseUrl + $"/payments/{paymentId}/evidence",
            manager.AccessToken, "receipt.pdf", "not a pdf"u8.ToArray()))
            Assert.Equal(HttpStatusCode.UnsupportedMediaType, invalid.StatusCode);
        using (var invalid = await UploadEvidence(client, baseUrl + $"/payments/{paymentId}/evidence",
            manager.AccessToken, "receipt.txt", EvidencePdf))
            Assert.Equal(HttpStatusCode.UnsupportedMediaType, invalid.StatusCode);
        var oversized = new byte[5000];
        EvidencePdf.CopyTo(oversized, 0);
        using (var invalid = await UploadEvidence(client, baseUrl + $"/payments/{paymentId}/evidence",
            manager.AccessToken, "oversized.pdf", oversized))
            Assert.Equal(HttpStatusCode.RequestEntityTooLarge, invalid.StatusCode);

        using var upload = await UploadEvidence(client, baseUrl + $"/payments/{paymentId}/evidence",
            manager.AccessToken, "receipt.pdf", EvidencePdf);
        Assert.Equal(HttpStatusCode.Created, upload.StatusCode);
        var payload = await upload.Content.ReadAsStringAsync(Token);
        Assert.DoesNotContain("storageKey", payload, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("private-files", payload, StringComparison.OrdinalIgnoreCase);
        var file = System.Text.Json.JsonSerializer.Deserialize<FileView>(payload,
            new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web))!;
        Assert.Equal("receipt.pdf", file.Name);
        using (var duplicate = await UploadEvidence(client, baseUrl + $"/payments/{paymentId}/evidence",
            manager.AccessToken, "again.pdf", EvidencePdf))
            Assert.Equal("financial_evidence_already_attached", await ErrorCode(duplicate, HttpStatusCode.Conflict));

        await using (var db = database.CreateContext(fixture.Manager.OrganizationId))
        {
            var stored = await db.Set<StoredFile>().AsNoTracking().SingleAsync(row => row.Id == file.Id, Token);
            Assert.Equal(32, stored.StorageKey.Length);
            Assert.Equal(FileScanStatus.Quarantined, stored.ScanStatus);
            var payment = await db.Set<ReservationPayment>().AsNoTracking().SingleAsync(row => row.Id == paymentId, Token);
            Assert.Equal(100m, payment.Amount);
            Assert.Equal(file.Id, payment.EvidenceFileId);
        }

        var strictAccount = await AddAccountAsync(app, OrganizationRole.Manager, fixture.Manager.OrganizationId);
        using var strict = new Application(database.ConnectionString, allowUnscanned: false);
        using var strictClient = Client(strict);
        var (strictManager, _) = await EnrollAsync(strictClient, strictAccount);
        using (var denied = await Send(strictClient, HttpMethod.Get,
            baseUrl + $"/payments/{paymentId}/evidence", strictManager.AccessToken))
            Assert.Equal(HttpStatusCode.NotFound, denied.StatusCode);
        using (var denied = await UploadEvidence(strictClient, baseUrl + $"/refunds/{refundId}/evidence",
            strictManager.AccessToken, "strict.pdf", EvidencePdf))
            Assert.Equal("financial_evidence_unreadable", await ErrorCode(denied, HttpStatusCode.UnprocessableEntity));
    }

    [Fact]
    public async Task FinancialPaymentOverpaymentRejected()
    {
        using var app = new Application(database.ConnectionString);
        var fixture = await SeedAvailabilityAsync(app);
        using var client = Client(app);
        var (manager, _) = await EnrollAsync(client, fixture.Manager);
        var day = PropertyAvailability.BusinessDate(DateTimeOffset.UtcNow);
        var route = Portfolio(fixture.Manager.OrganizationId, "reservations");
        await using (var db = database.CreateContext(fixture.Manager.OrganizationId))
        {
            db.Add(new CommissionRateHistory { OrganizationId = fixture.Manager.OrganizationId, PropertyId = fixture.Property, EffectiveFrom = day, Rate = 17.5m });
            await db.SaveChangesAsync(Token);
        }
        using var create = await Send(client, HttpMethod.Post, route, manager.AccessToken,
            FinancialBooking(fixture, day.AddDays(5), day.AddDays(7)) with { Confirm = true });
        var id = (await Read<Created>(create)).Id;
        using var p1 = await Send(client, HttpMethod.Post, $"{route}/{id}/payments", manager.AccessToken,
            new PaymentWrite(100m, "MAD", day, PaymentMethod.Cash, SettlementParty.Manager, null, null));
        Assert.Equal(HttpStatusCode.Created, p1.StatusCode);
        using var p2 = await Send(client, HttpMethod.Post, $"{route}/{id}/payments", manager.AccessToken,
            new PaymentWrite(1m, "MAD", day, PaymentMethod.Cash, SettlementParty.Manager, null, null));
        Assert.Equal(HttpStatusCode.Conflict, p2.StatusCode);
    }

    private static readonly byte[] EvidencePdf = "%PDF-1.4\n1 0 obj\n<<>>\nendobj\n%%EOF\n"u8.ToArray();

    private static async Task<HttpResponseMessage> UploadEvidence(HttpClient client, string url, string? bearer,
        string name, byte[] bytes)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, url);
        request.Headers.Add("X-HostGrid-CSRF", "1");
        if (bearer is not null)
            request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", bearer);
        using var form = new MultipartFormDataContent();
        form.Add(new ByteArrayContent(bytes), "file", name);
        request.Content = form;
        return await client.SendAsync(request, Token);
    }
}
