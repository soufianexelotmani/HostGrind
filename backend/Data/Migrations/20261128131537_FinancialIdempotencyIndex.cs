using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HostGrid.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class FinancialIdempotencyIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ReservationRefund_OrganizationId_ReservationId",
                schema: "booking",
                table: "ReservationRefund");

            migrationBuilder.DropIndex(
                name: "IX_ReservationPayment_OrganizationId_ReservationId",
                schema: "booking",
                table: "ReservationPayment");

            migrationBuilder.AlterColumn<string>(
                name: "IdempotencyKey",
                schema: "booking",
                table: "ReservationRefund",
                type: "nvarchar(450)",
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(max)",
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "IdempotencyKey",
                schema: "booking",
                table: "ReservationPayment",
                type: "nvarchar(450)",
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(max)",
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_ReservationRefund_OrganizationId_ReservationId_IdempotencyKey",
                schema: "booking",
                table: "ReservationRefund",
                columns: new[] { "OrganizationId", "ReservationId", "IdempotencyKey" },
                unique: true,
                filter: "[IdempotencyKey] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ReservationPayment_OrganizationId_ReservationId_IdempotencyKey",
                schema: "booking",
                table: "ReservationPayment",
                columns: new[] { "OrganizationId", "ReservationId", "IdempotencyKey" },
                unique: true,
                filter: "[IdempotencyKey] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ReservationRefund_OrganizationId_ReservationId_IdempotencyKey",
                schema: "booking",
                table: "ReservationRefund");

            migrationBuilder.DropIndex(
                name: "IX_ReservationPayment_OrganizationId_ReservationId_IdempotencyKey",
                schema: "booking",
                table: "ReservationPayment");

            migrationBuilder.AlterColumn<string>(
                name: "IdempotencyKey",
                schema: "booking",
                table: "ReservationRefund",
                type: "nvarchar(max)",
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(450)",
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "IdempotencyKey",
                schema: "booking",
                table: "ReservationPayment",
                type: "nvarchar(max)",
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(450)",
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_ReservationRefund_OrganizationId_ReservationId",
                schema: "booking",
                table: "ReservationRefund",
                columns: new[] { "OrganizationId", "ReservationId" });

            migrationBuilder.CreateIndex(
                name: "IX_ReservationPayment_OrganizationId_ReservationId",
                schema: "booking",
                table: "ReservationPayment",
                columns: new[] { "OrganizationId", "ReservationId" });
        }
    }
}
