using FluentValidation;
using HostGrid.Api.DTOs.Booking;

namespace HostGrid.Api.Validators;

internal static class ReservationValidation
{
    internal static void Register(IServiceCollection services)
    {
        SecurityValidationFilter.Add<ReservationWrite>(services, Configure);
        SecurityValidationFilter.Add<ConfirmReservation>(services, rules =>
            rules.RuleFor(row => row.Version).Must(version => version is { Length: 8 }));
        SecurityValidationFilter.Add<ExpireReservation>(services, rules =>
        {
            rules.RuleFor(row => row.Version).Must(version => version is { Length: 8 });
            rules.RuleFor(row => row.Reason).NotEmpty().MaximumLength(1000);
        });
        SecurityValidationFilter.Add<RecordStayEvent>(services, rules =>
        {
            rules.RuleFor(row => row.Version).Must(version => version is { Length: 8 });
            rules.RuleFor(row => row.TimestampReason).MaximumLength(1000);
            rules.RuleFor(row => row.AcknowledgedWarnings).Must(warnings => warnings is null || warnings.Count <= 8);
        });
        SecurityValidationFilter.Add<DeclareNoShow>(services, rules =>
        {
            rules.RuleFor(row => row.Version).Must(version => version is { Length: 8 });
            rules.RuleFor(row => row.Reason).NotEmpty().MaximumLength(1000);
        });
        SecurityValidationFilter.Add<EarlyDeparture>(services, rules =>
        {
            rules.RuleFor(row => row.Version).Must(version => version is { Length: 8 });
            rules.RuleFor(row => row.Reason).NotEmpty().MaximumLength(1000);
            rules.RuleFor(row => row.TimestampReason).MaximumLength(1000);
            rules.RuleFor(row => row.AcknowledgedWarnings).Must(warnings => warnings is null || warnings.Count <= 8);
        });
        SecurityValidationFilter.Add<ReleaseReservationNights>(services, rules =>
        {
            rules.RuleFor(row => row.Version).Must(version => version is { Length: 8 });
            rules.RuleFor(row => row.Reason).NotEmpty().MaximumLength(1000);
            rules.RuleFor(row => row.ReleaseDate).NotEmpty();
        });
        SecurityValidationFilter.Add<ExtendReservation>(services, rules =>
        {
            rules.RuleFor(row => row.Version).Must(version => version is { Length: 8 });
            rules.RuleFor(row => row.Reason).NotEmpty().MaximumLength(1000);
            rules.RuleFor(row => row.AdditionalPrices).Must(prices => prices is { Count: >= 1 and <= 366 });
        });
    }

    internal static void Configure(InlineValidator<ReservationWrite> rules)
    {
        rules.RuleFor(row => row.PropertyId).NotEmpty();
        rules.RuleFor(row => row.GuestId).NotEmpty();
        rules.RuleFor(row => row.Source).IsInEnum();
        rules.RuleFor(row => row.Notes).MaximumLength(4000);
        rules.RuleFor(row => row.ExternalBookingId).MaximumLength(200);
        rules.RuleFor(row => row.Version).Must(version => version is null || version.Length == 8);
        rules.RuleFor(row => row.NightlyPrices).Must(prices => prices is null || prices.Count <= 366);
    }
}
