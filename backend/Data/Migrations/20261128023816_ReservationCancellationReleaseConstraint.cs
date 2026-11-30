using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HostGrid.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class ReservationCancellationReleaseConstraint : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Reservation_AvailabilityRelease",
                schema: "booking",
                table: "Reservation");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Reservation_AvailabilityRelease",
                schema: "booking",
                table: "Reservation",
                sql: "([AvailabilityReleasedFrom] IS NULL AND [AvailabilityReleasedAt] IS NULL AND [AvailabilityReleasedBy] IS NULL) OR ([AvailabilityReleasedFrom] IS NOT NULL AND [AvailabilityReleasedAt] IS NOT NULL AND [AvailabilityReleasedBy] IS NOT NULL AND [AvailabilityReleasedFrom] >= [CheckInDate] AND [AvailabilityReleasedFrom] < [CheckOutDate] AND ([Status] = 5 AND [ActualCheckInAt] IS NULL OR [Status] = 3 AND [ActualCheckOutAt] IS NOT NULL OR [Status] = 4 AND [ActualCheckInAt] IS NULL))");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Reservation_AvailabilityRelease",
                schema: "booking",
                table: "Reservation");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Reservation_AvailabilityRelease",
                schema: "booking",
                table: "Reservation",
                sql: "([AvailabilityReleasedFrom] IS NULL AND [AvailabilityReleasedAt] IS NULL AND [AvailabilityReleasedBy] IS NULL) OR ([AvailabilityReleasedFrom] IS NOT NULL AND [AvailabilityReleasedAt] IS NOT NULL AND [AvailabilityReleasedBy] IS NOT NULL AND [AvailabilityReleasedFrom] >= [CheckInDate] AND [AvailabilityReleasedFrom] < [CheckOutDate] AND ([Status] = 5 AND [ActualCheckInAt] IS NULL OR [Status] = 3 AND [ActualCheckOutAt] IS NOT NULL))");
        }
    }
}
