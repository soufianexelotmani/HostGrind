using HostGrid.Api.Enums;
using HostGrid.Api.Security;

namespace HostGrid.Api.Services;

internal enum ReservationAction : short
{
    Confirm,
    Expire,
    CheckIn,
    CheckOut,
    NoShow,
    Extend,
    EarlyCheckout,
    Release,
    Cancel
}

internal static class ReservationLifecycleRules
{
    internal static ReservationStatus Next(ReservationStatus current, ReservationAction action)
        => Target(current, action) ?? throw new SecurityRequestException(409,
            "The action is not allowed for this reservation status.", "reservation_lifecycle_transition_invalid");

    internal static IEnumerable<ReservationAction> Allowed(ReservationStatus current)
        => Enum.GetValues<ReservationAction>().Where(action => Target(current, action).HasValue);

    private static ReservationStatus? Target(ReservationStatus current, ReservationAction action) => (current, action) switch
    {
        (ReservationStatus.Pending, ReservationAction.Confirm) => ReservationStatus.Confirmed,
        (ReservationStatus.Pending, ReservationAction.Expire) => ReservationStatus.Cancelled,
        (ReservationStatus.Pending, ReservationAction.Cancel) => ReservationStatus.Cancelled,
        (ReservationStatus.Confirmed, ReservationAction.Cancel) => ReservationStatus.Cancelled,
        (ReservationStatus.Confirmed, ReservationAction.CheckIn) => ReservationStatus.CheckedIn,
        (ReservationStatus.Confirmed, ReservationAction.NoShow) => ReservationStatus.NoShow,
        (ReservationStatus.CheckedIn, ReservationAction.CheckOut or ReservationAction.EarlyCheckout) => ReservationStatus.CheckedOut,
        (ReservationStatus.CheckedIn, ReservationAction.Extend) => ReservationStatus.CheckedIn,
        (ReservationStatus.NoShow or ReservationStatus.CheckedOut, ReservationAction.Release) => current,
        _ => null
    };
}
