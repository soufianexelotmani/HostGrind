using System.Net;
using HostGrid.Api.DTOs.Booking;
using HostGrid.Api.DTOs.Properties;
using HostGrid.Api.Entities.Booking;
using HostGrid.Api.Entities.Finance;
using HostGrid.Api.Entities.Property;
using HostGrid.Api.Enums;
using HostGrid.Api.Services;
using Microsoft.EntityFrameworkCore;

namespace HostGrid.Persistence.Tests;

public sealed partial class AuthenticationTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task CheckoutRecordsDepartureWithoutExtendingOrSettling(int checkoutOffset)
    {
        using var app = new Application(database.ConnectionString);
        var fixture = await SeedAvailabilityAsync(app);
        using var client = Client(app);
        var (manager, _) = await EnrollAsync(client, fixture.Manager);
        var day = PropertyAvailability.BusinessDate(DateTimeOffset.UtcNow);
        var checkout = day.AddDays(checkoutOffset);
        var row = await InsertReservationAsync(fixture, new(day.AddDays(-3), checkout), ReservationStatus.CheckedIn, actual: true);
        var path = Portfolio(fixture.Manager.OrganizationId, $"reservations/{row.Id}/check-out");
        using var warning = await Send(client, HttpMethod.Post, path, manager.AccessToken,
            new RecordStayEvent(row.RowVersion, null, null, []));
        Assert.Equal("reservation_warning_acknowledgement_required", await ErrorCode(warning, HttpStatusCode.Conflict));
        var request = new RecordStayEvent(row.RowVersion, null, null, ["payment_balance_unverified", "overdue_stay"]);
        using var chronology = await Send(client, HttpMethod.Post, path, manager.AccessToken,
            request with { ActualAt = DateTimeOffset.UtcNow.AddDays(-4), TimestampReason = "Synthetic impossible departure" });
        Assert.Equal("reservation_departure_chronology_invalid", await ErrorCode(chronology, HttpStatusCode.Conflict));
        using var success = await Send(client, HttpMethod.Post, path, manager.AccessToken, request);
        Assert.Equal(HttpStatusCode.NoContent, success.StatusCode);
        using var duplicate = await Send(client, HttpMethod.Post, path, manager.AccessToken, request);
        Assert.Equal("availability_stale", await ErrorCode(duplicate, HttpStatusCode.Conflict));
        await using var db = database.CreateContext(fixture.Manager.OrganizationId);
        var saved = await db.Set<Reservation>().AsNoTracking().SingleAsync(item => item.Id == row.Id, Token);
        Assert.Equal(ReservationStatus.CheckedOut, saved.Status);
        Assert.Equal(checkout, saved.CheckOutDate);
        Assert.Equal(row.PaymentStatus, saved.PaymentStatus);
        Assert.Equal(row.CommissionAmount, saved.CommissionAmount);
        var history = await db.Set<ReservationStatusHistory>().SingleAsync(item => item.ReservationId == row.Id, Token);
        Assert.Equal(saved.ActualCheckOutAt, history.EffectiveAt);
        Assert.Equal("checked_out", history.ActionCode);
        Assert.Equal(checkoutOffset < 0, history.AcknowledgedWarnings!.Contains("overdue_stay"));
    }

    [Theory]
    [InlineData(0, true, 0, HttpStatusCode.NoContent)]
    [InlineData(-1, true, 1, HttpStatusCode.NoContent)]
    [InlineData(-1, true, -1, HttpStatusCode.Conflict)]
    [InlineData(0, true, 3, HttpStatusCode.Conflict)]
    [InlineData(0, false, null, HttpStatusCode.NoContent)]
    [InlineData(-4, false, null, HttpStatusCode.NoContent)]
    [InlineData(1, false, null, HttpStatusCode.Conflict)]
    public async Task NoShowHonorsCasablancaReleaseAndRetainedHolds(int startOffset, bool release,
        int? releaseOffset, HttpStatusCode expected)
    {
        using var app = new Application(database.ConnectionString);
        var fixture = await SeedAvailabilityAsync(app);
        using var client = Client(app);
        var (manager, _) = await EnrollAsync(client, fixture.Manager);
        var day = PropertyAvailability.BusinessDate(DateTimeOffset.UtcNow);
        var start = day.AddDays(startOffset);
        var end = start.AddDays(3);
        var row = await InsertReservationAsync(fixture, new(start, end), ReservationStatus.Confirmed);
        var boundary = releaseOffset is int offset ? day.AddDays(offset) : (DateOnly?)null;
        var path = Portfolio(fixture.Manager.OrganizationId, $"reservations/{row.Id}/no-show");
        using var result = await Send(client, HttpMethod.Post, path, manager.AccessToken,
            new DeclareNoShow(row.RowVersion, "Synthetic absence", release, boundary));
        Assert.Equal(expected, result.StatusCode);

        await using var db = database.CreateContext(fixture.Manager.OrganizationId);
        var saved = await db.Set<Reservation>().AsNoTracking().SingleAsync(item => item.Id == row.Id, Token);
        var changed = expected == HttpStatusCode.NoContent;
        Assert.Equal(changed ? ReservationStatus.NoShow : ReservationStatus.Confirmed, saved.Status);
        Assert.Equal(changed ? boundary : null, saved.AvailabilityReleasedFrom);
        Assert.Equal(start, saved.CheckInDate);
        Assert.Equal(end, saved.CheckOutDate);
        Assert.Equal(row.CommissionAmount, saved.CommissionAmount);
        Assert.Null(saved.ActualCheckInAt);
        Assert.Null(saved.ActualCheckOutAt);
        Assert.Equal(changed ? 1 : 0, await db.Set<ReservationStatusHistory>().CountAsync(item => item.ReservationId == row.Id, Token));
        if (changed && start <= day && day < end)
        {
            var summaryPath = Portfolio(fixture.Manager.OrganizationId,
                $"calendar/summary?date={day:yyyy-MM-dd}&propertyId={fixture.Property}");
            using var summaryResponse = await Send(client, HttpMethod.Get, summaryPath, manager.AccessToken);
            var summary = await Read<CalendarSummary>(summaryResponse);
            Assert.Equal(0, summary.OccupiedProperties);
            Assert.Equal(boundary == day ? 1 : 0, summary.AvailableProperties);

            if (boundary is DateOnly open)
            {
                var bookings = Portfolio(fixture.Manager.OrganizationId, "reservations");
                using var booked = await Send(client, HttpMethod.Post, bookings, manager.AccessToken,
                    Booking(fixture, open, open.AddDays(1)));
                Assert.Equal(HttpStatusCode.Created, booked.StatusCode);
            }
        }
    }

    [Fact]
    public async Task ExternalStayExtensionAppendsAcceptedPricesAndKeepsCommissionRate()
    {
        using var app = new Application(database.ConnectionString);
        var fixture = await SeedAvailabilityAsync(app);
        using var client = Client(app);
        var (manager, _) = await EnrollAsync(client, fixture.Manager);
        var day = PropertyAvailability.BusinessDate(DateTimeOffset.UtcNow);
        await using var db = database.CreateContext(fixture.Manager.OrganizationId);
        db.Add(new CommissionRateHistory { OrganizationId = fixture.Manager.OrganizationId, PropertyId = fixture.Property,
            EffectiveFrom = day, Rate = 17.5m });
        await db.SaveChangesAsync(Token);
        var route = Portfolio(fixture.Manager.OrganizationId, "reservations");
        using var create = await Send(client, HttpMethod.Post, route, manager.AccessToken,
            Booking(fixture, day, day.AddDays(2)) with { Confirm = true });
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var path = $"{route}/{(await Read<Created>(create)).Id}";
        var before = await Detail();
        using var arrival = await Send(client, HttpMethod.Post, path + "/check-in", manager.AccessToken,
            new RecordStayEvent(before.Version, null, null, ["property_cleaning"]));
        Assert.Equal(HttpStatusCode.NoContent, arrival.StatusCode);
        var checkedIn = await Detail();
        var request = new ExtendReservation(checkedIn.Version, day.AddDays(3), "Synthetic extension", true,
            30m, null, [new(day.AddDays(2), 30m)]);
        using var rejected = await Send(client, HttpMethod.Post, path + "/extend", manager.AccessToken,
            request with { IncrementalAmount = 31m });
        Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
        Assert.Equal(checkedIn.Version, (await Detail()).Version);
        using var extension = await Send(client, HttpMethod.Post, path + "/extend", manager.AccessToken, request);
        Assert.Equal(HttpStatusCode.NoContent, extension.StatusCode);
        var extended = await Detail();
        Assert.Equal(before.Pricing!.Nights, extended.Pricing!.Nights.Take(2));
        Assert.Equal(30m, extended.Pricing.Nights.Last().Amount);
        Assert.Equal(before.CommissionRate, extended.CommissionRate);
        Assert.Equal(22.75m, extended.CommissionAmount);
        Assert.Equal(ReservationStatus.CheckedIn, extended.Summary.Status);

        var closure = new MonthlyClosure { OrganizationId = fixture.Manager.OrganizationId, PropertyId = fixture.Property,
            OwnerId = fixture.OwnerId, Year = (short)day.Year, Month = (short)day.Month,
            Status = ClosureStatus.Closed, ClosedAt = DateTime.UtcNow, ClosedById = fixture.Manager.UserId };
        db.Add(closure);
        await db.SaveChangesAsync(Token);
        using var closed = await Send(client, HttpMethod.Post, path + "/extend", manager.AccessToken,
            request with { Version = extended.Version, NewCheckOutDate = day.AddDays(4), AdditionalPrices = [new(day.AddDays(3), 30m)] });
        Assert.Equal("financial_period_closed", await ErrorCode(closed, HttpStatusCode.Conflict));
        var afterConflict = await Detail();
        Assert.Equal(extended.Version, afterConflict.Version);
        Assert.Equal(extended.Pricing.Nights, afterConflict.Pricing!.Nights);
        var retainedClosure = await db.Set<MonthlyClosure>().AsNoTracking().SingleAsync(item => item.Id == closure.Id, Token);
        Assert.Equal(closure.RowVersion, retainedClosure.RowVersion);

        async Task<ReservationView> Detail()
        {
            using var response = await Send(client, HttpMethod.Get, path, manager.AccessToken);
            return await Read<ReservationView>(response);
        }
    }

    [Fact]
    public async Task PendingConfirmationAndExpirationAreVersionedAndKeepAcceptedPricesAndPayments()
    {
        using var app = new Application(database.ConnectionString);
        var fixture = await SeedAvailabilityAsync(app);
        using var client = Client(app);
        var (manager, _) = await EnrollAsync(client, fixture.Manager);
        var (owner, _) = await LoginAsync(client, fixture.Owner);
        var day = PropertyAvailability.BusinessDate(DateTimeOffset.UtcNow);
        await using var db = database.CreateContext(fixture.Manager.OrganizationId);
        db.Add(new CommissionRateHistory { OrganizationId = fixture.Manager.OrganizationId, PropertyId = fixture.Property,
            EffectiveFrom = day, Rate = 17.5m });
        await db.SaveChangesAsync(Token);
        var route = Portfolio(fixture.Manager.OrganizationId, "reservations");
        var pending = await Create(Booking(fixture, day, day.AddDays(2)));
        var path = $"{route}/{pending.Summary.Id}";
        using var forbidden = await Send(client, HttpMethod.Post, path + "/confirm", owner.AccessToken,
            new ConfirmReservation(pending.Version));
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        var competing = await Task.WhenAll(
            Send(client, HttpMethod.Post, path + "/confirm", manager.AccessToken, new ConfirmReservation(pending.Version)),
            Send(client, HttpMethod.Post, path + "/confirm", manager.AccessToken, new ConfirmReservation(pending.Version)));
        try
        {
            Assert.Single(competing, response => response.StatusCode == HttpStatusCode.NoContent);
            var stale = Assert.Single(competing, response => response.StatusCode == HttpStatusCode.Conflict);
            Assert.Equal("availability_stale", await ErrorCode(stale, HttpStatusCode.Conflict));
        }
        finally { foreach (var response in competing) response.Dispose(); }
        var confirmed = await Detail(pending.Summary.Id);
        Assert.Equal(ReservationStatus.Confirmed, confirmed.Summary.Status);
        Assert.Equal(day, confirmed.ConfirmationDate);
        Assert.Equal(17.5m, confirmed.CommissionRate);
        Assert.Equal(17.5m, confirmed.CommissionAmount);
        Assert.Equal(PaymentStatus.Unpaid, confirmed.Summary.PaymentStatus);
        Assert.Equal(pending.Pricing!.Nights.ToArray(), confirmed.Pricing!.Nights.ToArray());
        Assert.Null(confirmed.GrossAmount);

        var expiring = await Create(Booking(fixture, day.AddDays(2), day.AddDays(3)));
        db.Add(new ReservationPayment { OrganizationId = fixture.Manager.OrganizationId, ReservationId = expiring.Summary.Id,
            Amount = 10m, PaidOn = day, Receiver = SettlementParty.Manager, Method = PaymentMethod.Cash });
        await db.SaveChangesAsync(Token);
        var expiration = $"{route}/{expiring.Summary.Id}/expire";
        using var expired = await Send(client, HttpMethod.Post, expiration, manager.AccessToken,
            new ExpireReservation(expiring.Version, "Synthetic hold no longer needed"));
        Assert.Equal(HttpStatusCode.NoContent, expired.StatusCode);
        using var repeated = await Send(client, HttpMethod.Post, expiration, manager.AccessToken,
            new ExpireReservation(expiring.Version, "Duplicate"));
        Assert.Equal(HttpStatusCode.Conflict, repeated.StatusCode);
        Assert.Equal(ReservationStatus.Cancelled, (await Detail(expiring.Summary.Id)).Summary.Status);
        Assert.Equal("PendingExpired", await db.Set<ReservationCancellation>().Where(row => row.ReservationId == expiring.Summary.Id)
            .Select(row => row.Reason).SingleAsync(Token));
        Assert.Single(await db.Set<ReservationPayment>().Where(row => row.ReservationId == expiring.Summary.Id).ToListAsync(Token));
        Assert.Equal(2, await db.Set<ReservationStatusHistory>().CountAsync(Token));
        await Create(Booking(fixture, day.AddDays(2), day.AddDays(3)));

        async Task<ReservationView> Create(ReservationWrite body)
        {
            using var response = await Send(client, HttpMethod.Post, route, manager.AccessToken, body);
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            return await Detail((await Read<Created>(response)).Id);
        }

        async Task<ReservationView> Detail(Guid id)
        {
            using var response = await Send(client, HttpMethod.Get, $"{route}/{id}", manager.AccessToken);
            return await Read<ReservationView>(response);
        }
    }

    [Fact]
    public async Task CheckInAndEarlyCheckoutAcknowledgeWarningsAndReleaseTheSelectedNightAtomically()
    {
        using var app = new Application(database.ConnectionString);
        var fixture = await SeedAvailabilityAsync(app);
        using var client = Client(app);
        var (manager, _) = await EnrollAsync(client, fixture.Manager);
        var day = PropertyAvailability.BusinessDate(DateTimeOffset.UtcNow);
        var row = await InsertReservationAsync(fixture, new(day, day.AddDays(3)), ReservationStatus.Confirmed);
        await using var db = database.CreateContext(fixture.Manager.OrganizationId);
        var property = await db.Set<Property>().SingleAsync(item => item.Id == fixture.Property, Token);
        property.OperationalStatus = OperationalStatus.NeedsCleaning;
        await db.SaveChangesAsync(Token);
        var path = Portfolio(fixture.Manager.OrganizationId, $"reservations/{row.Id}");
        var arrival = new RecordStayEvent(row.RowVersion, null, null, null);
        using var missingWarning = await Send(client, HttpMethod.Post, path + "/check-in", manager.AccessToken, arrival);
        Assert.Equal("reservation_warning_acknowledgement_required", await ErrorCode(missingWarning, HttpStatusCode.Conflict));
        using var future = await Send(client, HttpMethod.Post, path + "/check-in", manager.AccessToken,
            arrival with { ActualAt = DateTimeOffset.UtcNow.AddHours(1), TimestampReason = "Synthetic future" });
        Assert.Equal("reservation_actual_time_invalid", await ErrorCode(future, HttpStatusCode.BadRequest));
        using var checkedIn = await Send(client, HttpMethod.Post, path + "/check-in", manager.AccessToken,
            arrival with { AcknowledgedWarnings = ["property_cleaning"] });
        Assert.Equal(HttpStatusCode.NoContent, checkedIn.StatusCode);
        var current = await db.Set<Reservation>().AsNoTracking().SingleAsync(item => item.Id == row.Id, Token);
        Assert.NotNull(current.ActualCheckInAt);
        using var departure = await Send(client, HttpMethod.Post, path + "/early-checkout", manager.AccessToken,
            new EarlyDeparture(current.RowVersion, "Synthetic trip ended early", null, null,
                ["payment_balance_unverified"], true, day.AddDays(1)));
        Assert.Equal(HttpStatusCode.NoContent, departure.StatusCode);
        var completed = await db.Set<Reservation>().AsNoTracking().SingleAsync(item => item.Id == row.Id, Token);
        Assert.Equal(ReservationStatus.CheckedOut, completed.Status);
        Assert.NotNull(completed.ActualCheckOutAt);
        Assert.Equal(day.AddDays(1), completed.AvailabilityReleasedFrom);
        Assert.Equal(row.CheckOutDate, completed.CheckOutDate);
        Assert.Equal(row.CommissionAmount, completed.CommissionAmount);
        Assert.Equal(row.PaymentStatus, completed.PaymentStatus);
        Assert.Equal(OperationalStatus.NeedsCleaning, property.OperationalStatus);
        using var historyResponse = await Send(client, HttpMethod.Get, path + "/lifecycle/history", manager.AccessToken);
        var history = await Read<Page<ReservationLifecycleEvent>>(historyResponse);
        Assert.Equal(2, history.Total);
        Assert.Equal("early_checkout", history.Items[0].Action);
        Assert.Equal("checked_in", history.Items[1].Action);
    }
}
