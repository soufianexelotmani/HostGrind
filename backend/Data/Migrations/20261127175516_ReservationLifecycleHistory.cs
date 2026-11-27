using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HostGrid.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class ReservationLifecycleHistory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ReservationStatusHistory_OrganizationId_ReservationId",
                schema: "booking",
                table: "ReservationStatusHistory");

            migrationBuilder.AddColumn<string>(
                name: "AcknowledgedWarnings",
                schema: "booking",
                table: "ReservationStatusHistory",
                type: "nvarchar(250)",
                maxLength: 250,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ActionCode",
                schema: "booking",
                table: "ReservationStatusHistory",
                type: "nvarchar(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "EffectiveAt",
                schema: "booking",
                table: "ReservationStatusHistory",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Reason",
                schema: "booking",
                table: "ReservationStatusHistory",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "ReleasedFrom",
                schema: "booking",
                table: "ReservationStatusHistory",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TimestampReason",
                schema: "booking",
                table: "ReservationStatusHistory",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AvailabilityReleaseReason",
                schema: "booking",
                table: "Reservation",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_ReservationStatusHistory_OrganizationId_ReservationId_ChangedAt",
                schema: "booking",
                table: "ReservationStatusHistory",
                columns: new[] { "OrganizationId", "ReservationId", "ChangedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ReservationStatusHistory_OrganizationId_ReservationId_ChangedAt",
                schema: "booking",
                table: "ReservationStatusHistory");

            migrationBuilder.DropColumn(
                name: "AcknowledgedWarnings",
                schema: "booking",
                table: "ReservationStatusHistory");

            migrationBuilder.DropColumn(
                name: "ActionCode",
                schema: "booking",
                table: "ReservationStatusHistory");

            migrationBuilder.DropColumn(
                name: "EffectiveAt",
                schema: "booking",
                table: "ReservationStatusHistory");

            migrationBuilder.DropColumn(
                name: "Reason",
                schema: "booking",
                table: "ReservationStatusHistory");

            migrationBuilder.DropColumn(
                name: "ReleasedFrom",
                schema: "booking",
                table: "ReservationStatusHistory");

            migrationBuilder.DropColumn(
                name: "TimestampReason",
                schema: "booking",
                table: "ReservationStatusHistory");

            migrationBuilder.DropColumn(
                name: "AvailabilityReleaseReason",
                schema: "booking",
                table: "Reservation");

            migrationBuilder.CreateIndex(
                name: "IX_ReservationStatusHistory_OrganizationId_ReservationId",
                schema: "booking",
                table: "ReservationStatusHistory",
                columns: new[] { "OrganizationId", "ReservationId" });
        }
    }
}
