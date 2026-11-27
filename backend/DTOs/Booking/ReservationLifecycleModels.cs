namespace HostGrid.Api.DTOs.Booking;

public sealed record ConfirmReservation(byte[] Version);
public sealed record ExpireReservation(byte[] Version, string Reason);
public sealed record RecordStayEvent(byte[] Version, DateTimeOffset? ActualAt, string? TimestampReason,
    IReadOnlyList<string>? AcknowledgedWarnings);
public sealed record DeclareNoShow(byte[] Version, string Reason, bool? ReleaseRemainingNights, DateOnly? ReleaseDate);
public sealed record EarlyDeparture(byte[] Version, string Reason, DateTimeOffset? ActualAt, string? TimestampReason,
    IReadOnlyList<string>? AcknowledgedWarnings, bool? ReleaseRemainingNights, DateOnly? ReleaseDate);
public sealed record ReleaseReservationNights(byte[] Version, string Reason, DateOnly ReleaseDate);
public sealed record StayExtensionPreview(DateOnly NewCheckOutDate);
public sealed record ExtendReservation(byte[] Version, DateOnly NewCheckOutDate, string Reason, bool AcceptAdditionalPricing,
    decimal? IncrementalAmount, decimal? IncrementalPlatformFees, IReadOnlyList<NightPriceWrite>? AdditionalPrices);
public sealed record ReservationLifecycleView(IReadOnlyList<string> Actions, IReadOnlyList<string> Warnings,
    DateOnly BusinessDate, DateTimeOffset? ActualCheckInAt, DateTimeOffset? ActualCheckOutAt,
    DateOnly? ReleasedFrom, DateTimeOffset? ReleasedAt, string? ReleaseReason);
public sealed record ReservationLifecycleEvent(Guid Id, string? Action, Enums.ReservationStatus PreviousStatus,
    Enums.ReservationStatus Status, Guid ActorId, DateTime RecordedAt, DateTime? EffectiveAt, string? Reason,
    string? TimestampReason, string? AcknowledgedWarnings, DateOnly? ReleasedFrom);
