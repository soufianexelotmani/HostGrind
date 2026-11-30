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
    public async Task FinancialLockTimeoutRejectedWithoutSideEffects()
    {
        using var app = new Application(database.ConnectionString, financialLockTimeout: 350);
        var fixture = await SeedAvailabilityAsync(app);
        using var client = Client(app);
        var (manager, _) = await EnrollAsync(client, fixture.Manager);
        var day = PropertyAvailability.BusinessDate(DateTimeOffset.UtcNow);
        var booking = FinancialBooking(fixture, day.AddDays(5), day.AddDays(7)) with { Confirm = true, GrossAmount = 5000m };
        var (route, before) = await SeedFinancialRaceAsync(client, fixture, manager.AccessToken, booking, day);
        var id = before.Summary.Id;
        var input = new PaymentWrite(2000m, "MAD", day, PaymentMethod.Cash, SettlementParty.Manager,
            null, null, IdempotencyKey: "timeout-retry");

        await using var holder = database.CreateContext(fixture.Manager.OrganizationId);
        await using (var transaction = await holder.Database.BeginTransactionAsync(Token))
        {
            await HoldFinancialLockAsync(holder, id);
            using var rejected = await Send(client, HttpMethod.Post, route + "/payments", manager.AccessToken, input)
                .WaitAsync(TimeSpan.FromSeconds(10), Token);
            Assert.Equal("financial_lock_timeout", await ErrorCode(rejected, HttpStatusCode.ServiceUnavailable));
            await AssertFinancialRecordsAsync(fixture, id, before.Version, ReservationStatus.Confirmed, PaymentStatus.PartiallyPaid, 3000m);
            using var snapshot = await Send(client, HttpMethod.Get, route + "/financial-summary", manager.AccessToken);
            var summary = await Read<FinancialSummaryView>(snapshot);
            Assert.Equal(5000m, summary.CurrentGuestAmountDue);
            Assert.Equal(3000m, summary.NetCashReceived);
            Assert.Equal(2000m, summary.OutstandingBalance);
            Assert.Equal(0m, summary.TotalRefundsExecuted);
            Assert.Equal(0m, summary.RefundPayable);
            await transaction.RollbackAsync(Token);
        }

        using var retried = await Send(client, HttpMethod.Post, route + "/payments", manager.AccessToken, input);
        Assert.Equal(HttpStatusCode.Created, retried.StatusCode);
        await AssertFinancialRecordsAsync(fixture, id, null, ReservationStatus.Confirmed, PaymentStatus.Paid, 3000m, 2000m);
        await using var persisted = database.CreateContext(fixture.Manager.OrganizationId);
        Assert.Equal(2000m, await persisted.Set<ReservationPayment>().Where(p => p.ReservationId == id &&
            p.IdempotencyKey == input.IdempotencyKey).Select(p => p.Amount).SingleAsync(Token));
        await using var probe = await holder.Database.BeginTransactionAsync(Token);
        await HoldFinancialLockAsync(holder, id);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task FinancialIndependentReservationsDoNotBlockEachOther(bool sameProperty)
    {
        using var app = new Application(database.ConnectionString, availabilityLockTimeout: 350);
        var fixture = await SeedAvailabilityAsync(app);
        using var client = Client(app);
        var (manager, _) = await EnrollAsync(client, fixture.Manager);
        var day = PropertyAvailability.BusinessDate(DateTimeOffset.UtcNow);
        var (firstRoute, first) = await SeedFinancialRaceAsync(client, fixture, manager.AccessToken,
            FinancialBooking(fixture, day.AddDays(5), day.AddDays(7)) with { Confirm = true, GrossAmount = 5000m }, day);
        var other = FinancialBooking(fixture, day.AddDays(8), day.AddDays(10)) with
        {
            PropertyId = sameProperty ? fixture.Property : fixture.Owner.PropertyId,
            GrossAmount = 4000m
        };
        var collection = Portfolio(fixture.Manager.OrganizationId, "reservations");
        using var created = await Send(client, HttpMethod.Post, collection, manager.AccessToken, other);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var secondId = (await Read<Created>(created)).Id;
        var secondRoute = collection + "/" + secondId;
        var payment = new PaymentWrite(1250m, "MAD", day, PaymentMethod.Cash, SettlementParty.Manager, null, null);

        await using var holder = database.CreateContext(fixture.Manager.OrganizationId);
        await using (var transaction = await holder.Database.BeginTransactionAsync(Token))
        {
            await HoldFinancialLockAsync(holder, first.Summary.Id);
            using var paid = await Send(client, HttpMethod.Post, secondRoute + "/payments", manager.AccessToken, payment)
                .WaitAsync(TimeSpan.FromSeconds(10), Token);
            Assert.Equal(HttpStatusCode.Created, paid.StatusCode);
            await AssertFinancialRecordsAsync(fixture, first.Summary.Id, first.Version, ReservationStatus.Confirmed,
                PaymentStatus.PartiallyPaid, 3000m);
            await AssertFinancialRecordsAsync(fixture, secondId, null, ReservationStatus.Pending,
                PaymentStatus.PartiallyPaid, 1250m);
            await HoldFinancialLockAsync(holder, secondId);
            await transaction.CommitAsync(Token);
        }

        using var next = await Send(client, HttpMethod.Post, firstRoute + "/payments", manager.AccessToken, payment);
        Assert.Equal(HttpStatusCode.Created, next.StatusCode);
        await AssertFinancialRecordsAsync(fixture, first.Summary.Id, null, ReservationStatus.Confirmed,
            PaymentStatus.PartiallyPaid, 3000m, 1250m);

        if (sameProperty)
        {
            using var detail = await Send(client, HttpMethod.Get, secondRoute, manager.AccessToken);
            var second = await Read<ReservationView>(detail);
            await using var propertyTransaction = await holder.Database.BeginTransactionAsync(Token);
            await HoldApplicationLockAsync(holder,
                $"hostgrid:availability:{fixture.Manager.OrganizationId:N}:{fixture.Property:N}");
            using var cancellation = await Send(client, HttpMethod.Post, secondRoute + "/cancel", manager.AccessToken,
                new CancellationWrite(second.Version, CancellationInitiator.Manager, "Cancellation", 0m, null, false, null, null))
                .WaitAsync(TimeSpan.FromSeconds(10), Token);
            Assert.Equal("availability_lock_timeout", await ErrorCode(cancellation, HttpStatusCode.ServiceUnavailable));
            await AssertFinancialRecordsAsync(fixture, secondId, second.Version, ReservationStatus.Pending,
                PaymentStatus.PartiallyPaid, 1250m);
        }
    }

    [Fact]
    public async Task FinancialStaleRowVersionRejected()
    {
        using var app = new Application(database.ConnectionString);
        var fixture = await SeedAvailabilityAsync(app);
        using var client = Client(app);
        var (manager, _) = await EnrollAsync(client, fixture.Manager);
        var day = PropertyAvailability.BusinessDate(DateTimeOffset.UtcNow);
        var booking = FinancialBooking(fixture, day.AddDays(5), day.AddDays(7)) with { Confirm = true, GrossAmount = 5000m };
        var (route, before) = await SeedFinancialRaceAsync(client, fixture, manager.AccessToken, booking, day);
        var id = before.Summary.Id;
        using var paid = await Send(client, HttpMethod.Post, route + "/payments", manager.AccessToken,
            new PaymentWrite(2000m, "MAD", day, PaymentMethod.Cash, SettlementParty.Manager, null, null));
        Assert.Equal(HttpStatusCode.Created, paid.StatusCode);
        using var detail = await Send(client, HttpMethod.Get, route, manager.AccessToken);
        var current = await Read<ReservationView>(detail);
        Assert.False(before.Version.SequenceEqual(current.Version));
        var cancel = new CancellationWrite(before.Version, CancellationInitiator.Manager, "Cancel after payment",
            1000m, 100m, true, booking.CheckInDate, null);
        using var stale = await Send(client, HttpMethod.Post, route + "/cancel", manager.AccessToken, cancel);
        Assert.Equal("availability_stale", await ErrorCode(stale, HttpStatusCode.Conflict));
        await AssertFinancialRecordsAsync(fixture, id, current.Version, ReservationStatus.Confirmed, PaymentStatus.Paid, 3000m, 2000m);

        using var retry = await Send(client, HttpMethod.Post, route + "/cancel", manager.AccessToken, cancel with { Version = current.Version });
        Assert.Equal(HttpStatusCode.OK, retry.StatusCode);
        await using var db = database.CreateContext(fixture.Manager.OrganizationId);
        var row = await db.Set<Reservation>().SingleAsync(r => r.Id == id, Token);
        Assert.Equal(ReservationStatus.Cancelled, row.Status);
        Assert.Equal(booking.CheckInDate, row.AvailabilityReleasedFrom);
        Assert.Equal(4000m, (await db.Set<ReservationCancellation>().SingleAsync(c => c.ReservationId == id, Token)).RefundPayable);
        Assert.Equal(1, await db.Set<AuditLog>().CountAsync(a => a.ResourceId == id && a.Action == "reservation_cancelled", Token));
    }

    [Fact]
    public async Task FinancialCancellationVersusExtension()
    {
        var gate = new FinancialLockGate();
        using var app = new Application(database.ConnectionString, bookingInterceptors: [gate]);
        var fixture = await SeedAvailabilityAsync(app);
        using var client = Client(app);
        var (manager, _) = await EnrollAsync(client, fixture.Manager);
        var day = PropertyAvailability.BusinessDate(DateTimeOffset.UtcNow);
        var booking = FinancialBooking(fixture, day, day.AddDays(2)) with { Confirm = true, GrossAmount = 5000m };
        var (route, confirmed) = await SeedFinancialRaceAsync(client, fixture, manager.AccessToken, booking, day);
        var id = confirmed.Summary.Id;
        var extension = new ExtendReservation(confirmed.Version, day.AddDays(3), "Extend stay", true, 500m, null,
            [new(day.AddDays(2), 500m)]);
        using var early = await Send(client, HttpMethod.Post, route + "/extend", manager.AccessToken, extension);
        Assert.Equal("reservation_lifecycle_transition_invalid", await ErrorCode(early, HttpStatusCode.Conflict));
        using var arrival = await Send(client, HttpMethod.Post, route + "/check-in", manager.AccessToken,
            new RecordStayEvent(confirmed.Version, null, null, []));
        Assert.Equal(HttpStatusCode.NoContent, arrival.StatusCode);
        using var detail = await Send(client, HttpMethod.Get, route, manager.AccessToken);
        var checkedIn = await Read<ReservationView>(detail);
        var cancel = new CancellationWrite(checkedIn.Version, CancellationInitiator.Manager, "Cancel stay", 0m, null, true, day, null);

        Task<HttpResponseMessage> Pay() => Send(client, HttpMethod.Post, route + "/payments", manager.AccessToken,
            new PaymentWrite(2000m, "MAD", day, PaymentMethod.Cash, SettlementParty.Manager, null, null));
        Task<HttpResponseMessage> Extend() => Send(client, HttpMethod.Post, route + "/extend", manager.AccessToken,
            extension with { Version = checkedIn.Version });
        var (paymentResponse, extensionResponse) = await RunFinancialRaceAsync(gate, id, Pay, Extend);
        using var paid = paymentResponse;
        using var stale = extensionResponse;
        Assert.Equal(HttpStatusCode.Created, paid.StatusCode);
        Assert.Equal("availability_stale", await ErrorCode(stale, HttpStatusCode.Conflict));

        using var latest = await Send(client, HttpMethod.Get, route, manager.AccessToken);
        var current = await Read<ReservationView>(latest);
        using var cancellation = await Send(client, HttpMethod.Post, route + "/cancel", manager.AccessToken,
            cancel with { Version = current.Version });
        Assert.Equal("reservation_cancellation_not_allowed", await ErrorCode(cancellation, HttpStatusCode.Conflict));
        await AssertFinancialRecordsAsync(fixture, id, current.Version, ReservationStatus.CheckedIn, PaymentStatus.Paid, 3000m, 2000m);

        await using var db = database.CreateContext(fixture.Manager.OrganizationId);
        var row = await db.Set<Reservation>().SingleAsync(r => r.Id == id, Token);
        Assert.Equal(booking.CheckInDate, row.CheckInDate);
        Assert.Equal(booking.CheckOutDate, row.CheckOutDate);
        Assert.Null(row.AvailabilityReleasedFrom);
        Assert.Equal(5000m, row.NetPlatformRevenue);
        Assert.Equal(20m, row.CommissionRateSnapshot);
        Assert.Equal(1000m, row.CommissionAmount);
        var prices = await db.Set<ReservationPriceRevision>().Include(p => p.Nights).SingleAsync(p => p.ReservationId == id, Token);
        Assert.Equal(new[] { 2500m, 2500m }, prices.Nights.OrderBy(n => n.Night).Select(n => n.Amount));
        Assert.False(await db.Set<ReservationStatusHistory>().AnyAsync(h => h.ReservationId == id &&
            h.NewStatus == ReservationStatus.Cancelled, Token));
        Assert.Equal(1, await db.Set<ReservationStatusHistory>().CountAsync(h => h.ReservationId == id &&
            h.NewStatus == ReservationStatus.CheckedIn, Token));
        Assert.False(await db.Set<AuditLog>().AnyAsync(a => a.ResourceId == id && a.Action == "reservation_stay_extended", Token));
        using var overlap = await Send(client, HttpMethod.Post, Portfolio(fixture.Manager.OrganizationId, "reservations"),
            manager.AccessToken, FinancialBooking(fixture, day.AddDays(1), day.AddDays(2)));
        Assert.Equal(HttpStatusCode.Conflict, overlap.StatusCode);
    }

    private async Task AssertFinancialRecordsAsync(BookingFixture fixture, Guid id, byte[]? version,
        ReservationStatus status, PaymentStatus paymentStatus, params decimal[] amounts)
    {
        await using var db = database.CreateContext(fixture.Manager.OrganizationId);
        var row = await db.Set<Reservation>().SingleAsync(r => r.Id == id, Token);
        Assert.Equal(status, row.Status);
        Assert.Equal(paymentStatus, row.PaymentStatus);
        if (version is not null)
            Assert.Equal(version, row.RowVersion);
        var payments = await db.Set<ReservationPayment>().Where(p => p.ReservationId == id).ToListAsync(Token);
        Assert.Equal(amounts.OrderDescending(), payments.Select(p => p.Amount).OrderDescending());
        Assert.All(payments, p => Assert.False(p.IsReversed));
        Assert.False(await db.Set<ReservationRefund>().AnyAsync(r => r.ReservationId == id, Token));
        Assert.False(await db.Set<ReservationCancellation>().AnyAsync(c => c.ReservationId == id, Token));
        var financialActions = await db.Set<AuditLog>().Where(a => a.ResourceId == id &&
            (a.Action.StartsWith("payment_") || a.Action.StartsWith("refund_") || a.Action == "reservation_cancelled"))
            .Select(a => a.Action).ToListAsync(Token);
        Assert.Equal(Enumerable.Repeat("payment_recorded", amounts.Length), financialActions);
    }

    private static Task HoldFinancialLockAsync(DbContext db, Guid reservationId)
        => HoldApplicationLockAsync(db, "hostgrid:auth:reservation-financial:" + reservationId);

    private static Task HoldApplicationLockAsync(DbContext db, string resource)
        => db.Database.ExecuteSqlInterpolatedAsync($"""
            DECLARE @result int;
            EXEC @result = sys.sp_getapplock @Resource = {resource},
                @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 0;
            IF @result < 0 THROW 51000, 'Fixture could not acquire the reservation financial lock.', 1;
            """, Token);
}

