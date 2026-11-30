using System.Net;
using System.Text.Json;
using HostGrid.Api.DTOs.Booking;
using HostGrid.Api.Entities.Booking;
using HostGrid.Api.Entities.Finance;
using HostGrid.Api.Entities.System;
using HostGrid.Api.Enums;
using HostGrid.Api.Services;
using Microsoft.EntityFrameworkCore;

namespace HostGrid.Persistence.Tests;

public sealed partial class AuthenticationTests
{
    private static readonly DateOnly ProtectedCashDate = new(2025, 1, 20);
    private static readonly DateOnly OpenCashDate = new(2025, 2, 10);

    [Fact]
    public Task ClosedPeriodCancellationRejected() => VerifyClosedCancellationAsync(false);

    [Fact]
    public Task FinancialCancellationAcrossClosedAndOpenPeriodsRejected() => VerifyClosedCancellationAsync(true);

    private async Task VerifyClosedCancellationAsync(bool mixed)
    {
        using var app = new Application(database.ConnectionString);
        using var client = Client(app);
        var (fixture, manager, route, stay) = await SetupPeriodStayAsync(app, client,
            mixed ? new(2025, 1, 31) : new(2025, 1, 15));
        using var payment = await Send(client, HttpMethod.Post, route + "/payments", manager, PeriodPayment(ProtectedCashDate));
        Assert.Equal(HttpStatusCode.Created, payment.StatusCode);
        using var detail = await Send(client, HttpMethod.Get, route, manager);
        var current = await Read<ReservationView>(detail);
        await CloseJanuaryAsync(fixture, stay.Id);
        var before = await PeriodSnapshotAsync(fixture, stay.Id, includeMutable: true);
        using var rejected = await Send(client, HttpMethod.Post, route + "/cancel", manager,
            CancellationFor(stay, release: true) with { Version = current.Version });
        Assert.Equal("financial_period_closed", await ErrorCode(rejected, HttpStatusCode.Conflict));
        using var revision = await Send(client, HttpMethod.Put, route, manager,
            FinancialBooking(fixture, stay.CheckInDate, stay.CheckOutDate) with
            {
                Source = stay.Source, GrossAmount = 900m, AcceptPriceChanges = true, Version = current.Version
            });
        Assert.Equal("financial_period_closed", await ErrorCode(revision, HttpStatusCode.Conflict));
        Assert.Equal(before, await PeriodSnapshotAsync(fixture, stay.Id, includeMutable: true));
    }

    [Fact]
    public async Task OpenPeriodCancellationSucceeds()
    {
        using var app = new Application(database.ConnectionString);
        using var client = Client(app);
        var (fixture, manager, route, stay) = await SetupPeriodStayAsync(app, client, new(2025, 2, 15));
        await CloseJanuaryAsync(fixture, stay.Id);
        var before = await PeriodSnapshotAsync(fixture, stay.Id, includeCancellation: false);
        using var response = await Send(client, HttpMethod.Post, route + "/cancel", manager, CancellationFor(stay));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var cancellation = await Read<CancellationView>(response);
        Assert.Equal(180m, cancellation.NetCancellationRevenue);
        Assert.Equal(36m, cancellation.CancellationCommission);
        Assert.Equal(before, await PeriodSnapshotAsync(fixture, stay.Id, includeCancellation: false));
        await using var db = database.CreateContext(fixture.Manager.OrganizationId);
        Assert.Equal(ReservationStatus.Cancelled, await db.Set<Reservation>().Where(r => r.Id == stay.Id)
            .Select(r => r.Status).SingleAsync(Token));
        Assert.Equal(1, await db.Set<AuditLog>().CountAsync(a => a.ResourceId == stay.Id && a.Action == "reservation_cancelled", Token));
    }

    [Fact]
    public async Task ClosedPeriodPaymentAllowedAppendOnly()
    {
        using var app = new Application(database.ConnectionString);
        using var client = Client(app);
        var (fixture, manager, route, stay) = await SetupPeriodStayAsync(app, client, new(2025, 1, 15), ReservationStatus.CheckedOut);
        await CloseJanuaryAsync(fixture, stay.Id);
        var original = await ReplaySummaryAsync(client, route, manager);
        var before = await PeriodSnapshotAsync(fixture, stay.Id, includeMutable: true);
        using (var rejected = await Send(client, HttpMethod.Post, route + "/payments", manager, PeriodPayment(ProtectedCashDate)))
            Assert.Equal("financial_period_closed", await ErrorCode(rejected, HttpStatusCode.Conflict));
        Assert.Equal(before, await PeriodSnapshotAsync(fixture, stay.Id, includeMutable: true));

        var protectedHistory = await PeriodSnapshotAsync(fixture, stay.Id);
        using var accepted = await Send(client, HttpMethod.Post, route + "/payments", manager, PeriodPayment(OpenCashDate));
        Assert.Equal(HttpStatusCode.Created, accepted.StatusCode);
        var payment = await Read<PaymentView>(accepted);
        Assert.Equal(OpenCashDate, payment.PaidOn);
        var after = await ReplaySummaryAsync(client, route, manager);
        Assert.Equal(original with { TotalPaymentsReceived = 300m, NetCashReceived = 300m,
            OutstandingBalance = 700m, PaymentStatus = PaymentStatus.PartiallyPaid }, after);
        await using var db = database.CreateContext(fixture.Manager.OrganizationId);
        Assert.Equal(payment.Id, (await db.Set<ReservationPayment>().SingleAsync(p => p.ReservationId == stay.Id, Token)).Id);
        Assert.Equal(1, await db.Set<AuditLog>().CountAsync(a => a.ResourceId == stay.Id && a.Action == "payment_recorded", Token));
        Assert.Equal(protectedHistory, await PeriodSnapshotAsync(fixture, stay.Id));
    }

    [Fact]
    public async Task ClosedPeriodSettlementRefundAllowedAppendOnly()
    {
        using var app = new Application(database.ConnectionString);
        using var client = Client(app);
        var (fixture, manager, route, stay) = await SetupPeriodStayAsync(app, client, new(2025, 1, 15));
        using var paid = await Send(client, HttpMethod.Post, route + "/payments", manager, PeriodPayment(ProtectedCashDate, 800m));
        Assert.Equal(HttpStatusCode.Created, paid.StatusCode);
        using var current = await Send(client, HttpMethod.Get, route, manager);
        var version = (await Read<ReservationView>(current)).Version;
        using var cancelled = await Send(client, HttpMethod.Post, route + "/cancel", manager, CancellationFor(stay) with { Version = version });
        Assert.Equal(HttpStatusCode.OK, cancelled.StatusCode);
        var cancellation = await Read<CancellationView>(cancelled);
        // Place the synthetic cancellation event in January without depending on the clock of the test host.
        await using (var seed = database.CreateContext(fixture.Manager.OrganizationId))
        {
            var entry = await seed.Set<ReservationCancellation>().SingleAsync(c => c.Id == cancellation.Id, Token);
            entry.CancelledAt = new DateTime(2025, 1, 20, 12, 0, 0, DateTimeKind.Utc);
            await seed.SaveChangesAsync(Token);
        }
        await CloseJanuaryAsync(fixture, stay.Id, cancellation.Id);
        var original = await ReplaySummaryAsync(client, route, manager);
        var before = await PeriodSnapshotAsync(fixture, stay.Id, includeMutable: true);
        var refund = new RefundWrite(250m, "MAD", ProtectedCashDate, PaymentMethod.Cash, SettlementParty.Manager,
            "External settlement", null, null, null);
        using (var denied = await Send(client, HttpMethod.Post, route + "/refunds", manager, refund))
            Assert.Equal("financial_period_closed", await ErrorCode(denied, HttpStatusCode.Conflict));
        Assert.Equal(before, await PeriodSnapshotAsync(fixture, stay.Id, includeMutable: true));
        var protectedHistory = await PeriodSnapshotAsync(fixture, stay.Id);
        using var accepted = await Send(client, HttpMethod.Post, route + "/refunds", manager, refund with { RefundedOn = OpenCashDate });
        Assert.Equal(HttpStatusCode.Created, accepted.StatusCode);
        var result = await Read<RefundView>(accepted);
        Assert.Equal(OpenCashDate, result.RefundedOn);
        var after = await ReplaySummaryAsync(client, route, manager);
        Assert.Equal(original with { TotalRefundsExecuted = 250m, NetCashReceived = 550m, RefundPayable = 350m,
            PaymentStatus = PaymentStatus.PartiallyRefunded }, after);
        var settled = await PeriodSnapshotAsync(fixture, stay.Id, includeMutable: true);
        using var excessive = await Send(client, HttpMethod.Post, route + "/refunds", manager,
            refund with { RefundedOn = OpenCashDate, Amount = 351m });
        Assert.Equal("refund_exceeds_eligible", await ErrorCode(excessive, HttpStatusCode.Conflict));
        Assert.Equal(settled, await PeriodSnapshotAsync(fixture, stay.Id, includeMutable: true));
        Assert.Equal(protectedHistory, await PeriodSnapshotAsync(fixture, stay.Id));
        await using var db = database.CreateContext(fixture.Manager.OrganizationId);
        Assert.Equal(result.Id, (await db.Set<ReservationRefund>().SingleAsync(r => r.ReservationId == stay.Id, Token)).Id);
        Assert.Equal(1, await db.Set<AuditLog>().CountAsync(a => a.ResourceId == stay.Id && a.Action == "refund_recorded", Token));
        Assert.Equal(144m, cancellation.NetCancellationRevenue - cancellation.CancellationCommission);
    }

    [Fact]
    public Task ClosedPeriodPaymentReversalRejected() => VerifyProtectedPaymentChangeAsync(false);

    [Fact]
    public Task ClosedPeriodPaymentCorrectionRejected() => VerifyProtectedPaymentChangeAsync(true);

    [Fact]
    public async Task ClosedPeriodExtensionPreservesEconomicHistory()
    {
        using var app = new Application(database.ConnectionString);
        using var client = Client(app);
        var (fixture, manager, route, stay) = await SetupPeriodStayAsync(app, client, new(2025, 1, 15), ReservationStatus.CheckedIn);
        await CloseJanuaryAsync(fixture, stay.Id);
        var before = await PeriodSnapshotAsync(fixture, stay.Id, includeMutable: true);
        using var extension = await Send(client, HttpMethod.Post, route + "/extend", manager, new ExtendReservation(
            stay.RowVersion, stay.CheckOutDate.AddDays(1), "Synthetic extension", true, 100m, null, [new(stay.CheckOutDate, 100m)]));
        Assert.Equal("financial_period_closed", await ErrorCode(extension, HttpStatusCode.Conflict));
        Assert.Equal(before, await PeriodSnapshotAsync(fixture, stay.Id, includeMutable: true));
    }

    private async Task VerifyProtectedPaymentChangeAsync(bool correction)
    {
        using var app = new Application(database.ConnectionString);
        using var client = Client(app);
        var (fixture, manager, route, stay) = await SetupPeriodStayAsync(app, client, new(2025, 1, 15));
        async Task<Guid> Pay(DateOnly date)
        {
            using var response = await Send(client, HttpMethod.Post, route + "/payments", manager,
                PeriodPayment(date) with { IdempotencyKey = date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) });
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            return (await Read<PaymentView>(response)).Id;
        }
        Task<HttpResponseMessage> Change(Guid id, DateOnly date) => correction
            ? Send(client, HttpMethod.Post, route + $"/payments/{id}/correct", manager,
                new PaymentCorrectionWrite(id, PeriodPayment(date, 200m), "Synthetic correction"))
            : Send(client, HttpMethod.Post, route + $"/payments/{id}/reverse", manager,
                new PaymentReversalWrite(id, "Synthetic reversal"));

        var closedId = await Pay(ProtectedCashDate);
        var openId = await Pay(OpenCashDate);
        await CloseJanuaryAsync(fixture, stay.Id);
        var before = await PeriodSnapshotAsync(fixture, stay.Id, includeMutable: true);
        using var replay = await Send(client, HttpMethod.Post, route + "/payments", manager,
            PeriodPayment(ProtectedCashDate) with { IdempotencyKey = "2025-01-20" });
        Assert.Equal(HttpStatusCode.Created, replay.StatusCode);
        Assert.Equal(closedId, (await Read<PaymentView>(replay)).Id);
        using var rejected = await Change(closedId, OpenCashDate);
        Assert.Equal("financial_period_closed", await ErrorCode(rejected, HttpStatusCode.Conflict));
        if (correction)
        {
            using var closedReplacement = await Change(openId, ProtectedCashDate);
            Assert.Equal("financial_period_closed", await ErrorCode(closedReplacement, HttpStatusCode.Conflict));
        }
        Assert.Equal(before, await PeriodSnapshotAsync(fixture, stay.Id, includeMutable: true));
        var historical = await PeriodSnapshotAsync(fixture, stay.Id);
        var summary = await ReplaySummaryAsync(client, route, manager);
        using var evidence = await UploadEvidence(client, route + $"/payments/{closedId}/evidence", manager, "receipt.pdf", EvidencePdf);
        Assert.Equal(HttpStatusCode.Created, evidence.StatusCode);
        Assert.Equal(summary, await ReplaySummaryAsync(client, route, manager));
        Assert.Equal(historical, await PeriodSnapshotAsync(fixture, stay.Id));
        using var allowed = await Change(openId, OpenCashDate);
        Assert.Equal(correction ? HttpStatusCode.Created : HttpStatusCode.NoContent, allowed.StatusCode);
        Assert.Equal(historical, await PeriodSnapshotAsync(fixture, stay.Id));
        await using var db = database.CreateContext(fixture.Manager.OrganizationId);
        Assert.False((await db.Set<ReservationPayment>().SingleAsync(p => p.Id == closedId, Token)).IsReversed);
        Assert.True((await db.Set<ReservationPayment>().SingleAsync(p => p.Id == openId, Token)).IsReversed);
    }

    private async Task<(BookingFixture Fixture, string? Manager, string Route, Reservation Stay)> SetupPeriodStayAsync(
        Application app, HttpClient client, DateOnly start, ReservationStatus status = ReservationStatus.Confirmed)
    {
        var fixture = await SeedAvailabilityAsync(app);
        var (manager, _) = await EnrollAsync(client, fixture.Manager);
        var stay = await InsertReservationAsync(fixture, new StayDates(start, start.AddDays(2)), status,
            actual: status is ReservationStatus.CheckedIn or ReservationStatus.CheckedOut);
        await using var db = database.CreateContext(fixture.Manager.OrganizationId);
        var priced = await db.Set<Reservation>().SingleAsync(r => r.Id == stay.Id, Token);
        priced.RevenueInputMode = RevenueInputMode.GrossWithFees;
        priced.GrossAmount = 1000m;
        priced.PlatformFees = 0m;
        if (status == ReservationStatus.Pending)
        {
            priced.CommissionRateSnapshot = null;
            priced.CommissionAmount = null;
        }
        db.Add(new ReservationPriceRevision
        {
            OrganizationId = fixture.Manager.OrganizationId, ReservationId = stay.Id, Number = 1,
            CheckInDate = start, CheckOutDate = start.AddDays(2), Mode = RevenueInputMode.GrossWithFees, GrossAmount = 1000m, PlatformFees = 0m, NetAmount = 1000m,
            ActorId = fixture.Manager.UserId, CreatedAt = new DateTime(2025, 1, 1, 12, 0, 0, DateTimeKind.Utc),
            Nights = [Night(start), Night(start.AddDays(1))]
        });
        await db.SaveChangesAsync(Token);
        return (fixture, manager.AccessToken, Portfolio(fixture.Manager.OrganizationId, "reservations") + "/" + stay.Id, priced);

        ReservationNightPrice Night(DateOnly date) => new()
        {
            OrganizationId = fixture.Manager.OrganizationId, Night = date, Amount = 500m, Source = "allocated"
        };
    }

    private async Task CloseJanuaryAsync(BookingFixture fixture, Guid id, Guid? cancellationId = null)
    {
        await using var db = database.CreateContext(fixture.Manager.OrganizationId);
        var row = await db.Set<Reservation>().SingleAsync(r => r.Id == id, Token);
        var closure = new MonthlyClosure
        {
            OrganizationId = fixture.Manager.OrganizationId, PropertyId = fixture.Property, OwnerId = fixture.OwnerId,
            Year = 2025, Month = 1, Status = ClosureStatus.Draft
        };
        var open = new MonthlyClosure
        {
            OrganizationId = fixture.Manager.OrganizationId, PropertyId = fixture.Property, OwnerId = fixture.OwnerId,
            Year = 2025, Month = 2, Status = ClosureStatus.Draft
        };
        db.AddRange(closure, open);
        await db.SaveChangesAsync(Token);
        for (var night = row.CheckInDate; night < row.CheckOutDate && cancellationId is null; night = night.AddDays(1))
        {
            var allocation = new ReservationNight
            {
                OrganizationId = fixture.Manager.OrganizationId, ReservationId = row.Id, PropertyId = row.PropertyId,
                NightDate = night, NetAmount = 500m, CommissionRateSnapshot = 20m, CommissionAmount = 100m
            };
            db.Add(allocation);
            await db.SaveChangesAsync(Token);
            var target = night.Month == 1 ? closure : open;
            target.NetPlatformRevenue += 500m;
            target.CommissionAmount += 100m;
            target.OwnerProfit += 400m;
            db.Add(new MonthlyClosureLine
            {
                OrganizationId = fixture.Manager.OrganizationId, ClosureId = target.Id, SourceId = allocation.Id,
                SourceType = FinanceSource.ReservationNight, PeriodStart = new(2025, night.Month, 1), Amount = 500m
            });
        }
        if (cancellationId is Guid source)
        {
            closure.NetPlatformRevenue = 180m;
            closure.CommissionAmount = 36m;
            closure.OwnerProfit = 144m;
            db.Add(new MonthlyClosureLine { OrganizationId = fixture.Manager.OrganizationId, ClosureId = closure.Id,
                SourceId = source, SourceType = FinanceSource.ReservationCancellation, PeriodStart = new(2025, 1, 1), Amount = 180m });
        }
        foreach (var payment in await db.Set<ReservationPayment>().Where(p => p.ReservationId == id && p.PaidOn.Month == 1).ToListAsync(Token))
            db.Add(new FinancialTransaction { OrganizationId = fixture.Manager.OrganizationId, Type = FinancialTransactionType.Receipt,
                SourceType = FinanceSource.ReservationPayment, SourceId = payment.Id, Amount = payment.Amount, OccurredOn = payment.PaidOn,
                Payer = SettlementParty.Guest, Receiver = SettlementParty.Manager, IdempotencyKey = payment.Id.ToString() });
        await db.SaveChangesAsync(Token);
        closure.Status = ClosureStatus.Closed;
        closure.ClosedAt = new DateTime(2025, 2, 1, 12, 0, 0, DateTimeKind.Utc);
        closure.ClosedById = fixture.Manager.UserId;
        await db.SaveChangesAsync(Token);
    }

    private async Task<string> PeriodSnapshotAsync(BookingFixture fixture, Guid id, bool includeMutable = false,
        bool includeCancellation = true)
    {
        await using var db = database.CreateContext(fixture.Manager.OrganizationId);
        var row = await db.Set<Reservation>().AsNoTracking().SingleAsync(r => r.Id == id, Token);
        var prices = await db.Set<ReservationPriceRevision>().AsNoTracking().Where(r => r.ReservationId == id)
            .OrderBy(r => r.Number).Include(r => r.Nights.OrderBy(n => n.Night)).ToArrayAsync(Token);
        var nights = await db.Set<ReservationNight>().AsNoTracking().Where(r => r.ReservationId == id).OrderBy(r => r.NightDate).ToArrayAsync(Token);
        var closures = await db.Set<MonthlyClosure>().AsNoTracking().Where(c => c.PropertyId == fixture.Property).OrderBy(c => c.Month).ToArrayAsync(Token);
        var closureIds = closures.Select(c => c.Id).ToArray();
        var lines = await db.Set<MonthlyClosureLine>().AsNoTracking().Where(l => closureIds.Contains(l.ClosureId)).OrderBy(l => l.Id).ToArrayAsync(Token);
        var movements = await db.Set<FinancialTransaction>().AsNoTracking().OrderBy(t => t.Id).ToArrayAsync(Token);
        var cancellations = await db.Set<ReservationCancellation>().AsNoTracking().Where(c => c.ReservationId == id).ToArrayAsync(Token);
        var payments = includeMutable ? await db.Set<ReservationPayment>().AsNoTracking().Where(p => p.ReservationId == id).OrderBy(p => p.Id).ToArrayAsync(Token) : null;
        var refunds = includeMutable ? await db.Set<ReservationRefund>().AsNoTracking().Where(r => r.ReservationId == id).OrderBy(r => r.Id).ToArrayAsync(Token) : null;
        var audits = await db.Set<AuditLog>().AsNoTracking().Where(a => a.ResourceId == id &&
            (includeMutable || includeCancellation && a.Action == "reservation_cancelled")).OrderBy(a => a.Id).ToArrayAsync(Token);
        return JsonSerializer.Serialize(new
        {
            row.CheckInDate, row.CheckOutDate, row.NetPlatformRevenue, row.CommissionRateSnapshot, row.CommissionAmount,
            prices, nights, closures, lines, movements, audits,
            row = includeMutable ? row : null, cancellations = includeMutable || includeCancellation ? cancellations : null,
            payments, refunds
        });
    }

    private static PaymentWrite PeriodPayment(DateOnly date, decimal amount = 300m)
        => new(amount, "MAD", date, PaymentMethod.Cash, SettlementParty.Manager, null, null);

    private static CancellationWrite CancellationFor(Reservation stay, bool release = false)
        => new(stay.RowVersion, CancellationInitiator.Manager, "Synthetic cancellation", 200m, 20m,
            release, release ? stay.CheckInDate : null, null);
}

