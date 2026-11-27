using System.Net;
using HostGrid.Api.DTOs.Auth;
using HostGrid.Api.DTOs.Booking;
using HostGrid.Api.DTOs.Properties;
using HostGrid.Api.Entities.Booking;
using HostGrid.Api.Entities.Finance;
using HostGrid.Api.Entities.Property;
using HostGrid.Api.Enums;
using HostGrid.Api.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace HostGrid.Persistence.Tests;

public sealed partial class AuthenticationTests
{
    [Fact]
    public async Task ConcurrentCheckInAndCheckOutRecordSingleLifecycleEvents()
    {
        using var app = new Application(database.ConnectionString);
        var fixture = await SeedAvailabilityAsync(app);
        using var client = Client(app);
        var (manager, _) = await EnrollAsync(client, fixture.Manager);
        var day = PropertyAvailability.BusinessDate(DateTimeOffset.UtcNow);
        var route = Portfolio(fixture.Manager.OrganizationId, "reservations");

        var arrival = await InsertReservationAsync(fixture, new(day, day.AddDays(3)), ReservationStatus.Confirmed);
        var path = $"{route}/{arrival.Id}";
        var arrivals = await Task.WhenAll(
            Send(client, HttpMethod.Post, path + "/check-in", manager.AccessToken,
                new RecordStayEvent(arrival.RowVersion, null, null, [])),
            Send(client, HttpMethod.Post, path + "/check-in", manager.AccessToken,
                new RecordStayEvent(arrival.RowVersion, null, null, [])));
        try
        {
            Assert.Single(arrivals, response => response.StatusCode == HttpStatusCode.NoContent);
            var stale = Assert.Single(arrivals, response => response.StatusCode == HttpStatusCode.Conflict);
            Assert.Equal("availability_stale", await ErrorCode(stale, HttpStatusCode.Conflict));
        }
        finally { foreach (var response in arrivals) response.Dispose(); }

        await using var db = database.CreateContext(fixture.Manager.OrganizationId);
        var checkedIn = await db.Set<Reservation>().AsNoTracking().SingleAsync(item => item.Id == arrival.Id, Token);
        Assert.Equal(ReservationStatus.CheckedIn, checkedIn.Status);
        Assert.NotNull(checkedIn.ActualCheckInAt);
        Assert.Equal(1, await db.Set<ReservationStatusHistory>()
            .CountAsync(item => item.ReservationId == arrival.Id && item.ActionCode == "checked_in", Token));

        var departure = await InsertReservationAsync(fixture, new(day.AddDays(-2), day), ReservationStatus.CheckedIn, actual: true);
        var departurePath = $"{route}/{departure.Id}";
        var request = new RecordStayEvent(departure.RowVersion, null, null, ["payment_balance_unverified"]);
        var departures = await Task.WhenAll(
            Send(client, HttpMethod.Post, departurePath + "/check-out", manager.AccessToken, request),
            Send(client, HttpMethod.Post, departurePath + "/check-out", manager.AccessToken, request));
        try
        {
            Assert.Single(departures, response => response.StatusCode == HttpStatusCode.NoContent);
            var stale = Assert.Single(departures, response => response.StatusCode == HttpStatusCode.Conflict);
            Assert.Equal("availability_stale", await ErrorCode(stale, HttpStatusCode.Conflict));
        }
        finally { foreach (var response in departures) response.Dispose(); }

        var completed = await db.Set<Reservation>().AsNoTracking().SingleAsync(item => item.Id == departure.Id, Token);
        Assert.Equal(ReservationStatus.CheckedOut, completed.Status);
        Assert.NotNull(completed.ActualCheckOutAt);
        Assert.Equal(1, await db.Set<ReservationStatusHistory>()
            .CountAsync(item => item.ReservationId == departure.Id && item.ActionCode == "checked_out", Token));
    }

    [Fact]
    public async Task CheckInRejectsEarlyArrivalCheckoutDateAndUnavailableProperty()
    {
        using var app = new Application(database.ConnectionString);
        var fixture = await SeedAvailabilityAsync(app);
        using var client = Client(app);
        var (manager, _) = await EnrollAsync(client, fixture.Manager);
        var day = PropertyAvailability.BusinessDate(DateTimeOffset.UtcNow);
        var route = Portfolio(fixture.Manager.OrganizationId, "reservations");

        var early = await InsertReservationAsync(fixture, new(day.AddDays(2), day.AddDays(4)), ReservationStatus.Confirmed);
        using var earlyResponse = await Send(client, HttpMethod.Post, $"{route}/{early.Id}/check-in", manager.AccessToken,
            new RecordStayEvent(early.RowVersion, null, null, []));
        Assert.Equal("reservation_arrival_outside_stay", await ErrorCode(earlyResponse, HttpStatusCode.Conflict));

        var closing = await InsertReservationAsync(fixture, new(day.AddDays(-1), day), ReservationStatus.Confirmed);
        using var closingResponse = await Send(client, HttpMethod.Post, $"{route}/{closing.Id}/check-in", manager.AccessToken,
            new RecordStayEvent(closing.RowVersion, null, null, []));
        Assert.Equal("reservation_arrival_outside_stay", await ErrorCode(closingResponse, HttpStatusCode.Conflict));

        await using (var db = database.CreateContext(fixture.Manager.OrganizationId))
        {
            (await db.Set<Property>().SingleAsync(item => item.Id == fixture.Property, Token)).Status = PropertyStatus.Inactive;
            await db.SaveChangesAsync(Token);
        }
        var inactive = await InsertReservationAsync(fixture, new(day, day.AddDays(2)), ReservationStatus.Confirmed);
        using var inactiveResponse = await Send(client, HttpMethod.Post, $"{route}/{inactive.Id}/check-in", manager.AccessToken,
            new RecordStayEvent(inactive.RowVersion, null, null, []));
        Assert.Equal("reservation_check_in_property_unavailable", await ErrorCode(inactiveResponse, HttpStatusCode.Conflict));

        await using (var db = database.CreateContext(fixture.Manager.OrganizationId))
        {
            var property = await db.Set<Property>().SingleAsync(item => item.Id == fixture.Property, Token);
            property.Status = PropertyStatus.Active;
            property.OperationalStatus = OperationalStatus.Maintenance;
            await db.SaveChangesAsync(Token);
        }
        using var maintenance = await Send(client, HttpMethod.Post, $"{route}/{inactive.Id}/check-in", manager.AccessToken,
            new RecordStayEvent(inactive.RowVersion, null, null, []));
        Assert.Equal("reservation_check_in_property_unavailable", await ErrorCode(maintenance, HttpStatusCode.Conflict));
    }

    [Fact]
    public async Task RetainedEarlyCheckoutHoldCanBeReleasedLater()
    {
        using var app = new Application(database.ConnectionString);
        var fixture = await SeedAvailabilityAsync(app);
        using var client = Client(app);
        var (manager, _) = await EnrollAsync(client, fixture.Manager);
        var day = PropertyAvailability.BusinessDate(DateTimeOffset.UtcNow);
        var route = Portfolio(fixture.Manager.OrganizationId, "reservations");
        var stay = await InsertReservationAsync(fixture, new(day, day.AddDays(3)), ReservationStatus.Confirmed);
        var path = $"{route}/{stay.Id}";
        using var arrival = await Send(client, HttpMethod.Post, path + "/check-in", manager.AccessToken,
            new RecordStayEvent(stay.RowVersion, null, null, []));
        Assert.Equal(HttpStatusCode.NoContent, arrival.StatusCode);

        await using var db = database.CreateContext(fixture.Manager.OrganizationId);
        var current = await db.Set<Reservation>().AsNoTracking().SingleAsync(item => item.Id == stay.Id, Token);
        using var departure = await Send(client, HttpMethod.Post, path + "/early-checkout", manager.AccessToken,
            new EarlyDeparture(current.RowVersion, "Synthetic early departure", null, null,
                ["payment_balance_unverified"], false, null));
        Assert.Equal(HttpStatusCode.NoContent, departure.StatusCode);
        var retained = await db.Set<Reservation>().AsNoTracking().SingleAsync(item => item.Id == stay.Id, Token);
        Assert.Equal(ReservationStatus.CheckedOut, retained.Status);
        Assert.Equal(day.AddDays(3), retained.CheckOutDate);
        Assert.Null(retained.AvailabilityReleasedFrom);

        using var blocked = await Send(client, HttpMethod.Post, route, manager.AccessToken, Booking(fixture, day.AddDays(1), day.AddDays(2)));
        Assert.Equal("booking_conflict", await ErrorCode(blocked, HttpStatusCode.Conflict));

        using var release = await Send(client, HttpMethod.Post, path + "/release", manager.AccessToken,
            new ReleaseReservationNights(retained.RowVersion, "Synthetic retained hold release", day.AddDays(1)));
        Assert.Equal(HttpStatusCode.NoContent, release.StatusCode);
        var released = await db.Set<Reservation>().AsNoTracking().SingleAsync(item => item.Id == stay.Id, Token);
        Assert.Equal(day.AddDays(1), released.AvailabilityReleasedFrom);
        Assert.Equal("Synthetic retained hold release", released.AvailabilityReleaseReason);
        Assert.Equal(day.AddDays(3), released.CheckOutDate);

        using var booked = await Send(client, HttpMethod.Post, route, manager.AccessToken, Booking(fixture, day.AddDays(1), day.AddDays(2)));
        Assert.Equal(HttpStatusCode.Created, booked.StatusCode);
    }

    [Fact]
    public async Task ExtensionRejectsOverlappingReservation()
    {
        using var app = new Application(database.ConnectionString);
        var fixture = await SeedAvailabilityAsync(app);
        using var client = Client(app);
        var (manager, _) = await EnrollAsync(client, fixture.Manager);
        var day = PropertyAvailability.BusinessDate(DateTimeOffset.UtcNow);
        var stay = await CheckedInStayAsync(client, manager, fixture, day, day.AddDays(1));
        var route = Portfolio(fixture.Manager.OrganizationId, "reservations");

        using var competing = await Send(client, HttpMethod.Post, route, manager.AccessToken, Booking(fixture, day.AddDays(1), day.AddDays(2)));
        Assert.Equal(HttpStatusCode.Created, competing.StatusCode);
        using var extension = await Send(client, HttpMethod.Post, $"{route}/{stay.Summary.Id}/extend", manager.AccessToken,
            new ExtendReservation(stay.Version, day.AddDays(2), "Synthetic extension", true, 30m, null, [new(day.AddDays(1), 30m)]));
        Assert.Equal("booking_conflict", await ErrorCode(extension, HttpStatusCode.Conflict));
    }

    [Fact]
    public async Task ExtensionRejectsOverlappingCalendarBlock()
    {
        using var app = new Application(database.ConnectionString);
        var fixture = await SeedAvailabilityAsync(app);
        using var client = Client(app);
        var (manager, _) = await EnrollAsync(client, fixture.Manager);
        var day = PropertyAvailability.BusinessDate(DateTimeOffset.UtcNow);
        var stay = await CheckedInStayAsync(client, manager, fixture, day, day.AddDays(1));
        var route = Portfolio(fixture.Manager.OrganizationId, "reservations");
        using var block = await Send(client, HttpMethod.Post, Portfolio(fixture.Manager.OrganizationId, "calendar-blocks"),
            manager.AccessToken, new CalendarBlockCreate(fixture.Property,
                new(day.AddDays(1), day.AddDays(2), CalendarBlockReason.OwnerUse, null, null)));
        Assert.Equal(HttpStatusCode.Created, block.StatusCode);

        using var extension = await Send(client, HttpMethod.Post, $"{route}/{stay.Summary.Id}/extend", manager.AccessToken,
            new ExtendReservation(stay.Version, day.AddDays(2), "Synthetic extension", true, 30m, null, [new(day.AddDays(1), 30m)]));
        Assert.Equal("calendar_block_conflict", await ErrorCode(extension, HttpStatusCode.Conflict));
    }

    [Fact]
    public async Task ConcurrentExtensionRequestsAppendNightsOnce()
    {
        using var app = new Application(database.ConnectionString);
        var fixture = await SeedAvailabilityAsync(app);
        using var client = Client(app);
        var (manager, _) = await EnrollAsync(client, fixture.Manager);
        var day = PropertyAvailability.BusinessDate(DateTimeOffset.UtcNow);
        var stay = await CheckedInStayAsync(client, manager, fixture, day, day.AddDays(1));
        var route = Portfolio(fixture.Manager.OrganizationId, "reservations");
        var path = $"{route}/{stay.Summary.Id}/extend";
        var request = new ExtendReservation(stay.Version, day.AddDays(2), "Synthetic extension", true, 30m, null,
            [new(day.AddDays(1), 30m)]);
        var results = await Task.WhenAll(Send(client, HttpMethod.Post, path, manager.AccessToken, request),
            Send(client, HttpMethod.Post, path, manager.AccessToken, request));
        try
        {
            Assert.Single(results, response => response.StatusCode == HttpStatusCode.NoContent);
            var stale = Assert.Single(results, response => response.StatusCode == HttpStatusCode.Conflict);
            Assert.Equal("availability_stale", await ErrorCode(stale, HttpStatusCode.Conflict));
        }
        finally { foreach (var response in results) response.Dispose(); }

        using var detail = await Send(client, HttpMethod.Get, $"{route}/{stay.Summary.Id}", manager.AccessToken);
        var extended = await Read<ReservationView>(detail);
        Assert.Equal(day.AddDays(2), extended.Summary.CheckOutDate);
        Assert.Equal(2, extended.Pricing!.Nights.Count);
        Assert.Equal(30m, extended.Pricing.Nights.Last().Amount);
        Assert.Equal(stay.CommissionRate, extended.CommissionRate);
    }

    [Fact]
    public async Task ExtensionAndEarlyCheckoutRaceLeavesConsistentFinalState()
    {
        using var app = new Application(database.ConnectionString);
        var fixture = await SeedAvailabilityAsync(app);
        using var client = Client(app);
        var (manager, _) = await EnrollAsync(client, fixture.Manager);
        var day = PropertyAvailability.BusinessDate(DateTimeOffset.UtcNow);
        var stay = await CheckedInStayAsync(client, manager, fixture, day, day.AddDays(1));
        var route = Portfolio(fixture.Manager.OrganizationId, "reservations");
        var path = $"{route}/{stay.Summary.Id}";
        var extension = Send(client, HttpMethod.Post, path + "/extend", manager.AccessToken,
            new ExtendReservation(stay.Version, day.AddDays(2), "Synthetic extension", true, 30m, null, [new(day.AddDays(1), 30m)]));
        var departure = Send(client, HttpMethod.Post, path + "/early-checkout", manager.AccessToken,
            new EarlyDeparture(stay.Version, "Synthetic early departure", null, null,
                ["payment_balance_unverified"], true, day));
        var results = await Task.WhenAll(extension, departure);
        try
        {
            Assert.Single(results, response => response.StatusCode == HttpStatusCode.NoContent);
            Assert.Single(results, response => response.StatusCode == HttpStatusCode.Conflict);
        }
        finally { foreach (var response in results) response.Dispose(); }

        await using var db = database.CreateContext(fixture.Manager.OrganizationId);
        var saved = await db.Set<Reservation>().AsNoTracking().SingleAsync(item => item.Id == stay.Summary.Id, Token);
        if (saved.Status == ReservationStatus.CheckedOut)
        {
            Assert.Equal(day.AddDays(1), saved.CheckOutDate);
            Assert.Equal(day, saved.AvailabilityReleasedFrom);
            Assert.NotNull(saved.ActualCheckOutAt);
        }
        else
        {
            Assert.Equal(ReservationStatus.CheckedIn, saved.Status);
            Assert.Equal(day.AddDays(2), saved.CheckOutDate);
            Assert.Null(saved.AvailabilityReleasedFrom);
            Assert.Null(saved.ActualCheckOutAt);
        }
        var expectedHistory = saved.Status == ReservationStatus.CheckedOut ? 2 : 1;
        Assert.Equal(expectedHistory, await db.Set<ReservationStatusHistory>().CountAsync(item => item.ReservationId == stay.Summary.Id, Token));
    }

    [Fact]
    public async Task FailedExtensionRollsBackRevisionNightsAndCheckout()
    {
        var rejection = new RejectRevisionSave();
        using var app = new Application(database.ConnectionString, bookingInterceptors: [rejection]);
        var fixture = await SeedAvailabilityAsync(app);
        using var client = Client(app);
        var (manager, _) = await EnrollAsync(client, fixture.Manager);
        var day = PropertyAvailability.BusinessDate(DateTimeOffset.UtcNow);
        var stay = await CheckedInStayAsync(client, manager, fixture, day, day.AddDays(1));
        var route = Portfolio(fixture.Manager.OrganizationId, "reservations");
        var path = $"{route}/{stay.Summary.Id}";
        var request = new ExtendReservation(stay.Version, day.AddDays(2), "Synthetic extension", true, 30m, null,
            [new(day.AddDays(1), 30m)]);

        rejection.Armed = true;
        using var failed = await Send(client, HttpMethod.Post, path + "/extend", manager.AccessToken, request);
        Assert.Equal(HttpStatusCode.InternalServerError, failed.StatusCode);
        await using var db = database.CreateContext(fixture.Manager.OrganizationId);
        var unchanged = await db.Set<Reservation>().AsNoTracking().SingleAsync(item => item.Id == stay.Summary.Id, Token);
        Assert.Equal(day.AddDays(1), unchanged.CheckOutDate);
        Assert.Equal(stay.Version, unchanged.RowVersion);
        Assert.Equal(1, await db.Set<ReservationPriceRevision>().CountAsync(item => item.ReservationId == stay.Summary.Id, Token));
        Assert.Equal(0, await db.Set<ReservationNight>().CountAsync(item => item.ReservationId == stay.Summary.Id, Token));

        rejection.Armed = false;
        using var retried = await Send(client, HttpMethod.Post, path + "/extend", manager.AccessToken, request);
        Assert.Equal(HttpStatusCode.NoContent, retried.StatusCode);
        Assert.Equal(day.AddDays(2), await db.Set<Reservation>().Where(item => item.Id == stay.Summary.Id)
            .Select(item => item.CheckOutDate).SingleAsync(Token));
    }

    [Fact]
    public async Task ConcurrentExpirationAndConfirmationCannotBothCommit()
    {
        using var app = new Application(database.ConnectionString);
        var fixture = await SeedAvailabilityAsync(app);
        using var client = Client(app);
        var (manager, _) = await EnrollAsync(client, fixture.Manager);
        var day = PropertyAvailability.BusinessDate(DateTimeOffset.UtcNow);
        await using (var db = database.CreateContext(fixture.Manager.OrganizationId))
        {
            db.Add(new CommissionRateHistory { OrganizationId = fixture.Manager.OrganizationId, PropertyId = fixture.Property,
                EffectiveFrom = day, Rate = 17.5m });
            await db.SaveChangesAsync(Token);
        }
        var route = Portfolio(fixture.Manager.OrganizationId, "reservations");
        using var create = await Send(client, HttpMethod.Post, route, manager.AccessToken,
            Booking(fixture, day.AddDays(5), day.AddDays(7)));
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var id = (await Read<Created>(create)).Id;
        using var detail = await Send(client, HttpMethod.Get, $"{route}/{id}", manager.AccessToken);
        var pending = await Read<ReservationView>(detail);
        var path = $"{route}/{id}";
        var results = await Task.WhenAll(
            Send(client, HttpMethod.Post, path + "/confirm", manager.AccessToken, new ConfirmReservation(pending.Version)),
            Send(client, HttpMethod.Post, path + "/expire", manager.AccessToken,
                new ExpireReservation(pending.Version, "Synthetic concurrent expiry")));
        try
        {
            Assert.Single(results, response => response.StatusCode == HttpStatusCode.NoContent);
            var stale = Assert.Single(results, response => response.StatusCode == HttpStatusCode.Conflict);
            Assert.Equal("availability_stale", await ErrorCode(stale, HttpStatusCode.Conflict));
        }
        finally { foreach (var response in results) response.Dispose(); }

        await using var context = database.CreateContext(fixture.Manager.OrganizationId);
        var saved = await context.Set<Reservation>().AsNoTracking().SingleAsync(item => item.Id == id, Token);
        var cancellation = await context.Set<ReservationCancellation>().AsNoTracking()
            .SingleOrDefaultAsync(item => item.ReservationId == id, Token);
        Assert.Contains(saved.Status, new[] { ReservationStatus.Confirmed, ReservationStatus.Cancelled });
        Assert.Equal(saved.Status == ReservationStatus.Cancelled, cancellation is not null);
        Assert.Equal(1, await context.Set<ReservationStatusHistory>().CountAsync(item => item.ReservationId == id, Token));
    }

    [Fact]
    public async Task ConfirmationAndExpirationUpdateCalendarSummary()
    {
        using var app = new Application(database.ConnectionString);
        var fixture = await SeedAvailabilityAsync(app);
        using var client = Client(app);
        var (manager, _) = await EnrollAsync(client, fixture.Manager);
        var day = PropertyAvailability.BusinessDate(DateTimeOffset.UtcNow);
        await using (var db = database.CreateContext(fixture.Manager.OrganizationId))
        {
            db.Add(new CommissionRateHistory { OrganizationId = fixture.Manager.OrganizationId, PropertyId = fixture.Property,
                EffectiveFrom = day, Rate = 17.5m });
            await db.SaveChangesAsync(Token);
        }
        var route = Portfolio(fixture.Manager.OrganizationId, "reservations");
        var confirmationDay = day.AddDays(5);
        using var create = await Send(client, HttpMethod.Post, route, manager.AccessToken,
            Booking(fixture, confirmationDay, confirmationDay.AddDays(1)));
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var id = (await Read<Created>(create)).Id;
        Assert.Equal(new CalendarSummary(confirmationDay, 0, 0, 0, 0, 0, 1), await Summary(confirmationDay));
        using var detail = await Send(client, HttpMethod.Get, $"{route}/{id}", manager.AccessToken);
        var pending = await Read<ReservationView>(detail);
        using var confirm = await Send(client, HttpMethod.Post, $"{route}/{id}/confirm", manager.AccessToken,
            new ConfirmReservation(pending.Version));
        Assert.Equal(HttpStatusCode.NoContent, confirm.StatusCode);
        Assert.Equal(new CalendarSummary(confirmationDay, 1, 0, 1, 0, 0, 0), await Summary(confirmationDay));

        var expirationDay = day.AddDays(8);
        using var expiring = await Send(client, HttpMethod.Post, route, manager.AccessToken,
            Booking(fixture, expirationDay, expirationDay.AddDays(1)));
        Assert.Equal(HttpStatusCode.Created, expiring.StatusCode);
        var expiringId = (await Read<Created>(expiring)).Id;
        using var expiringDetail = await Send(client, HttpMethod.Get, $"{route}/{expiringId}", manager.AccessToken);
        var expiringView = await Read<ReservationView>(expiringDetail);
        using var expire = await Send(client, HttpMethod.Post, $"{route}/{expiringId}/expire", manager.AccessToken,
            new ExpireReservation(expiringView.Version, "Synthetic hold expiry"));
        Assert.Equal(HttpStatusCode.NoContent, expire.StatusCode);
        Assert.Equal(new CalendarSummary(expirationDay, 0, 0, 0, 1, 0, 0), await Summary(expirationDay));

        async Task<CalendarSummary> Summary(DateOnly date)
        {
            var path = Portfolio(fixture.Manager.OrganizationId, "calendar/summary") +
                $"?date={date:yyyy-MM-dd}&propertyId={fixture.Property}";
            using var response = await Send(client, HttpMethod.Get, path, manager.AccessToken);
            var body = await response.Content.ReadAsStringAsync(Token);
            Assert.True(response.IsSuccessStatusCode, body);
            return Assert.IsType<CalendarSummary>(System.Text.Json.JsonSerializer.Deserialize<CalendarSummary>(body,
                new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web)));
        }
    }

    private async Task<ReservationView> CheckedInStayAsync(HttpClient client, AuthResponse manager, BookingFixture fixture,
        DateOnly start, DateOnly checkout)
    {
        await using (var db = database.CreateContext(fixture.Manager.OrganizationId))
        {
            db.Add(new CommissionRateHistory { OrganizationId = fixture.Manager.OrganizationId, PropertyId = fixture.Property,
                EffectiveFrom = start, Rate = 17.5m });
            await db.SaveChangesAsync(Token);
        }
        var route = Portfolio(fixture.Manager.OrganizationId, "reservations");
        using var create = await Send(client, HttpMethod.Post, route, manager.AccessToken,
            Booking(fixture, start, checkout) with { Confirm = true });
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var id = (await Read<Created>(create)).Id;
        using var detail = await Send(client, HttpMethod.Get, $"{route}/{id}", manager.AccessToken);
        var view = await Read<ReservationView>(detail);
        using var arrival = await Send(client, HttpMethod.Post, $"{route}/{id}/check-in", manager.AccessToken,
            new RecordStayEvent(view.Version, null, null, []));
        Assert.Equal(HttpStatusCode.NoContent, arrival.StatusCode);
        using var current = await Send(client, HttpMethod.Get, $"{route}/{id}", manager.AccessToken);
        return await Read<ReservationView>(current);
    }

    private sealed class RejectRevisionSave : SaveChangesInterceptor
    {
        internal bool Armed { get; set; }

        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData,
            InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (Armed && eventData.Context!.ChangeTracker.Entries<ReservationPriceRevision>()
                    .Any(entry => entry.State == EntityState.Added))
                throw new DbUpdateException("Simulated lifecycle revision write failure.");
            return base.SavingChangesAsync(eventData, result, cancellationToken);
        }
    }
}
