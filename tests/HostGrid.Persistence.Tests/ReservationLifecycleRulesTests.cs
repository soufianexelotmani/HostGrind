using HostGrid.Api.Enums;
using HostGrid.Api.Security;
using HostGrid.Api.Services;

namespace HostGrid.Persistence.Tests;

public sealed class ReservationLifecycleRulesTests
{
    [Fact]
    public void OnlyApprovedActionsCanTransitionEachReservationStatus()
    {
        var approved = new Dictionary<(ReservationStatus, ReservationAction), ReservationStatus>
        {
            [(ReservationStatus.Pending, ReservationAction.Confirm)] = ReservationStatus.Confirmed,
            [(ReservationStatus.Pending, ReservationAction.Expire)] = ReservationStatus.Cancelled,
            [(ReservationStatus.Pending, ReservationAction.Cancel)] = ReservationStatus.Cancelled,
            [(ReservationStatus.Confirmed, ReservationAction.Cancel)] = ReservationStatus.Cancelled,
            [(ReservationStatus.Confirmed, ReservationAction.CheckIn)] = ReservationStatus.CheckedIn,
            [(ReservationStatus.Confirmed, ReservationAction.NoShow)] = ReservationStatus.NoShow,
            [(ReservationStatus.CheckedIn, ReservationAction.CheckOut)] = ReservationStatus.CheckedOut,
            [(ReservationStatus.CheckedIn, ReservationAction.Extend)] = ReservationStatus.CheckedIn,
            [(ReservationStatus.CheckedIn, ReservationAction.EarlyCheckout)] = ReservationStatus.CheckedOut,
            [(ReservationStatus.CheckedOut, ReservationAction.Release)] = ReservationStatus.CheckedOut,
            [(ReservationStatus.NoShow, ReservationAction.Release)] = ReservationStatus.NoShow
        };

        foreach (var status in Enum.GetValues<ReservationStatus>())
        foreach (var action in Enum.GetValues<ReservationAction>())
        {
            if (approved.TryGetValue((status, action), out var expected))
                Assert.Equal(expected, ReservationLifecycleRules.Next(status, action));
            else
            {
                var error = Assert.Throws<SecurityRequestException>(() => ReservationLifecycleRules.Next(status, action));
                Assert.Equal(409, error.Status);
                Assert.Equal("reservation_lifecycle_transition_invalid", error.Code);
            }
        }
    }
}
