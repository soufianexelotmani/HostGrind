using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HostGrid.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class ReservationFinancialManagement : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_ReservationPayment_Method",
                schema: "booking",
                table: "ReservationPayment");

            migrationBuilder.AddColumn<string>(
                name: "Currency",
                schema: "booking",
                table: "ReservationRefund",
                type: "nvarchar(3)",
                maxLength: 3,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<Guid>(
                name: "EvidenceFileId",
                schema: "booking",
                table: "ReservationRefund",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsReversed",
                schema: "booking",
                table: "ReservationRefund",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<short>(
                name: "Method",
                schema: "booking",
                table: "ReservationRefund",
                type: "smallint",
                nullable: false,
                defaultValue: (short)0);

            migrationBuilder.AddColumn<string>(
                name: "Reason",
                schema: "booking",
                table: "ReservationRefund",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTime>(
                name: "RecordedAt",
                schema: "booking",
                table: "ReservationRefund",
                type: "datetime2",
                nullable: false,
                defaultValue: new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified));

            migrationBuilder.AddColumn<Guid>(
                name: "RecordedBy",
                schema: "booking",
                table: "ReservationRefund",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<Guid>(
                name: "ReversedByRefundId",
                schema: "booking",
                table: "ReservationRefund",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<byte[]>(
                name: "RowVersion",
                schema: "booking",
                table: "ReservationRefund",
                type: "rowversion",
                rowVersion: true,
                nullable: false,
                defaultValue: new byte[0]);

            migrationBuilder.AddColumn<string>(
                name: "Currency",
                schema: "booking",
                table: "ReservationPayment",
                type: "nvarchar(3)",
                maxLength: 3,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<Guid>(
                name: "EvidenceFileId",
                schema: "booking",
                table: "ReservationPayment",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsReversed",
                schema: "booking",
                table: "ReservationPayment",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "Notes",
                schema: "booking",
                table: "ReservationPayment",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "RecordedAt",
                schema: "booking",
                table: "ReservationPayment",
                type: "datetime2",
                nullable: false,
                defaultValue: new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified));

            migrationBuilder.AddColumn<Guid>(
                name: "RecordedBy",
                schema: "booking",
                table: "ReservationPayment",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<Guid>(
                name: "ReplacedByPaymentId",
                schema: "booking",
                table: "ReservationPayment",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ReversesPaymentId",
                schema: "booking",
                table: "ReservationPayment",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<byte[]>(
                name: "RowVersion",
                schema: "booking",
                table: "ReservationPayment",
                type: "rowversion",
                rowVersion: true,
                nullable: false,
                defaultValue: new byte[0]);

            migrationBuilder.AddColumn<decimal>(
                name: "ActualPlatformFees",
                schema: "booking",
                table: "ReservationCancellation",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "AvailabilityReleasedFrom",
                schema: "booking",
                table: "ReservationCancellation",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "CancellationCommission",
                schema: "booking",
                table: "ReservationCancellation",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<short>(
                name: "Initiator",
                schema: "booking",
                table: "ReservationCancellation",
                type: "smallint",
                nullable: false,
                defaultValue: (short)0);

            migrationBuilder.AddColumn<decimal>(
                name: "NetCancellationRevenue",
                schema: "booking",
                table: "ReservationCancellation",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "OutstandingBalance",
                schema: "booking",
                table: "ReservationCancellation",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "RecordedAt",
                schema: "booking",
                table: "ReservationCancellation",
                type: "datetime2",
                nullable: false,
                defaultValue: new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified));

            migrationBuilder.AddColumn<Guid>(
                name: "RecordedBy",
                schema: "booking",
                table: "ReservationCancellation",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<decimal>(
                name: "RefundPayable",
                schema: "booking",
                table: "ReservationCancellation",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<byte[]>(
                name: "RowVersion",
                schema: "booking",
                table: "ReservationCancellation",
                type: "rowversion",
                rowVersion: true,
                nullable: false,
                defaultValue: new byte[0]);

            migrationBuilder.AddCheckConstraint(
                name: "CK_ReservationPayment_Method",
                schema: "booking",
                table: "ReservationPayment",
                sql: "[Method] BETWEEN 0 AND 4");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_ReservationPayment_Method",
                schema: "booking",
                table: "ReservationPayment");

            migrationBuilder.DropColumn(
                name: "Currency",
                schema: "booking",
                table: "ReservationRefund");

            migrationBuilder.DropColumn(
                name: "EvidenceFileId",
                schema: "booking",
                table: "ReservationRefund");

            migrationBuilder.DropColumn(
                name: "IsReversed",
                schema: "booking",
                table: "ReservationRefund");

            migrationBuilder.DropColumn(
                name: "Method",
                schema: "booking",
                table: "ReservationRefund");

            migrationBuilder.DropColumn(
                name: "Reason",
                schema: "booking",
                table: "ReservationRefund");

            migrationBuilder.DropColumn(
                name: "RecordedAt",
                schema: "booking",
                table: "ReservationRefund");

            migrationBuilder.DropColumn(
                name: "RecordedBy",
                schema: "booking",
                table: "ReservationRefund");

            migrationBuilder.DropColumn(
                name: "ReversedByRefundId",
                schema: "booking",
                table: "ReservationRefund");

            migrationBuilder.DropColumn(
                name: "RowVersion",
                schema: "booking",
                table: "ReservationRefund");

            migrationBuilder.DropColumn(
                name: "Currency",
                schema: "booking",
                table: "ReservationPayment");

            migrationBuilder.DropColumn(
                name: "EvidenceFileId",
                schema: "booking",
                table: "ReservationPayment");

            migrationBuilder.DropColumn(
                name: "IsReversed",
                schema: "booking",
                table: "ReservationPayment");

            migrationBuilder.DropColumn(
                name: "Notes",
                schema: "booking",
                table: "ReservationPayment");

            migrationBuilder.DropColumn(
                name: "RecordedAt",
                schema: "booking",
                table: "ReservationPayment");

            migrationBuilder.DropColumn(
                name: "RecordedBy",
                schema: "booking",
                table: "ReservationPayment");

            migrationBuilder.DropColumn(
                name: "ReplacedByPaymentId",
                schema: "booking",
                table: "ReservationPayment");

            migrationBuilder.DropColumn(
                name: "ReversesPaymentId",
                schema: "booking",
                table: "ReservationPayment");

            migrationBuilder.DropColumn(
                name: "RowVersion",
                schema: "booking",
                table: "ReservationPayment");

            migrationBuilder.DropColumn(
                name: "ActualPlatformFees",
                schema: "booking",
                table: "ReservationCancellation");

            migrationBuilder.DropColumn(
                name: "AvailabilityReleasedFrom",
                schema: "booking",
                table: "ReservationCancellation");

            migrationBuilder.DropColumn(
                name: "CancellationCommission",
                schema: "booking",
                table: "ReservationCancellation");

            migrationBuilder.DropColumn(
                name: "Initiator",
                schema: "booking",
                table: "ReservationCancellation");

            migrationBuilder.DropColumn(
                name: "NetCancellationRevenue",
                schema: "booking",
                table: "ReservationCancellation");

            migrationBuilder.DropColumn(
                name: "OutstandingBalance",
                schema: "booking",
                table: "ReservationCancellation");

            migrationBuilder.DropColumn(
                name: "RecordedAt",
                schema: "booking",
                table: "ReservationCancellation");

            migrationBuilder.DropColumn(
                name: "RecordedBy",
                schema: "booking",
                table: "ReservationCancellation");

            migrationBuilder.DropColumn(
                name: "RefundPayable",
                schema: "booking",
                table: "ReservationCancellation");

            migrationBuilder.DropColumn(
                name: "RowVersion",
                schema: "booking",
                table: "ReservationCancellation");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ReservationPayment_Method",
                schema: "booking",
                table: "ReservationPayment",
                sql: "[Method] BETWEEN 0 AND 3");
        }
    }
}
