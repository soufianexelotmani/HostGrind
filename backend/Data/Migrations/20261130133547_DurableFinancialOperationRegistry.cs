using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HostGrid.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class DurableFinancialOperationRegistry : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddUniqueConstraint(
                name: "AK_ReservationRefund_OrganizationId_Id_ReservationId",
                schema: "booking",
                table: "ReservationRefund",
                columns: new[] { "OrganizationId", "Id", "ReservationId" });

            migrationBuilder.AddUniqueConstraint(
                name: "AK_ReservationCancellation_OrganizationId_Id_ReservationId",
                schema: "booking",
                table: "ReservationCancellation",
                columns: new[] { "OrganizationId", "Id", "ReservationId" });

            migrationBuilder.CreateTable(
                name: "FinancialOperation",
                schema: "finance",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CreationOrder = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    OrganizationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ReservationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ClientRequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Kind = table.Column<byte>(type: "tinyint", nullable: false),
                    State = table.Column<byte>(type: "tinyint", nullable: false),
                    InitiatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ResolvedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Fingerprint = table.Column<byte[]>(type: "binary(32)", nullable: false),
                    FingerprintVersion = table.Column<short>(type: "smallint", nullable: false),
                    PreparedIntent = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    CancellationBasis = table.Column<byte[]>(type: "binary(12)", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2(7)", nullable: false),
                    CompletedAt = table.Column<DateTime>(type: "datetime2(7)", nullable: true),
                    OriginalPaymentId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ResultPaymentId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ResultRefundId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ResultCancellationId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ResultCode = table.Column<string>(type: "varchar(80)", unicode: false, maxLength: 80, nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinancialOperation", x => x.Id);
                    table.CheckConstraint("CK_FinancialOperation_CancellationBasis", "([Kind] = 3 AND [CancellationBasis] IS NOT NULL) OR ([Kind] <> 3 AND [CancellationBasis] IS NULL)");
                    table.CheckConstraint("CK_FinancialOperation_Identity", "[Id] <> '00000000-0000-0000-0000-000000000000' AND\n[ClientRequestId] <> '00000000-0000-0000-0000-000000000000' AND\n[OrganizationId] <> '00000000-0000-0000-0000-000000000000' AND\n[ReservationId] <> '00000000-0000-0000-0000-000000000000' AND\n[InitiatedBy] <> '00000000-0000-0000-0000-000000000000' AND [FingerprintVersion] > 0");
                    table.CheckConstraint("CK_FinancialOperation_KindState", "[Kind] BETWEEN 1 AND 5 AND [State] BETWEEN 1 AND 4");
                    table.CheckConstraint("CK_FinancialOperation_ResultShape", "([State] <> 2 AND [OriginalPaymentId] IS NULL AND [ResultPaymentId] IS NULL\n    AND [ResultRefundId] IS NULL AND [ResultCancellationId] IS NULL\n    AND ([State] <> 4 OR [ResultCode] = 'financial_operation_abandoned'))\nOR\n([State] = 2 AND [ResultCode] IS NOT NULL AND (\n    ([Kind] = 1 AND [ResultCode] = 'payment_recorded' AND [ResultPaymentId] IS NOT NULL\n        AND [OriginalPaymentId] IS NULL AND [ResultRefundId] IS NULL AND [ResultCancellationId] IS NULL)\n    OR ([Kind] = 2 AND [ResultCode] = 'refund_recorded' AND [ResultRefundId] IS NOT NULL\n        AND [OriginalPaymentId] IS NULL AND [ResultPaymentId] IS NULL AND [ResultCancellationId] IS NULL)\n    OR ([Kind] = 3 AND [ResultCode] = 'reservation_cancelled' AND [ResultCancellationId] IS NOT NULL\n        AND [OriginalPaymentId] IS NULL AND [ResultPaymentId] IS NULL AND [ResultRefundId] IS NULL)\n    OR ([Kind] = 4 AND [ResultCode] = 'payment_corrected' AND [OriginalPaymentId] IS NOT NULL\n        AND [ResultPaymentId] IS NOT NULL AND [OriginalPaymentId] <> [ResultPaymentId]\n        AND [ResultRefundId] IS NULL AND [ResultCancellationId] IS NULL)\n    OR ([Kind] = 5 AND [ResultCode] = 'payment_reversed' AND [OriginalPaymentId] IS NOT NULL\n        AND [ResultPaymentId] IS NULL AND [ResultRefundId] IS NULL AND [ResultCancellationId] IS NULL)))");
                    table.CheckConstraint("CK_FinancialOperation_StateShape", "([State] = 1 AND [PreparedIntent] IS NOT NULL AND ISJSON([PreparedIntent]) = 1\n    AND DATALENGTH([PreparedIntent]) <= 16384\n    AND [CompletedAt] IS NULL AND [ResolvedBy] IS NULL AND [ResultCode] IS NULL)\nOR\n([State] <> 1 AND [PreparedIntent] IS NULL\n    AND [CompletedAt] IS NOT NULL AND [CompletedAt] >= [CreatedAt]\n    AND [ResolvedBy] IS NOT NULL AND [ResultCode] IS NOT NULL\n    AND [ResolvedBy] <> '00000000-0000-0000-0000-000000000000'\n    AND DATALENGTH([ResultCode]) > 0\n    AND [ResultCode] COLLATE Latin1_General_100_BIN2 NOT LIKE '%[^a-z0-9_]%'\n    AND DATALENGTH([ResultCode]) = LEN([ResultCode])\n    AND ([State] = 4 OR [ResolvedBy] = [InitiatedBy]))");
                    table.ForeignKey(
                        name: "FK_FinancialOperation_ApplicationUser_InitiatedBy",
                        column: x => x.InitiatedBy,
                        principalSchema: "identity",
                        principalTable: "ApplicationUser",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_FinancialOperation_ApplicationUser_ResolvedBy",
                        column: x => x.ResolvedBy,
                        principalSchema: "identity",
                        principalTable: "ApplicationUser",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_FinancialOperation_ReservationCancellation_OrganizationId_ResultCancellationId_ReservationId",
                        columns: x => new { x.OrganizationId, x.ResultCancellationId, x.ReservationId },
                        principalSchema: "booking",
                        principalTable: "ReservationCancellation",
                        principalColumns: new[] { "OrganizationId", "Id", "ReservationId" });
                    table.ForeignKey(
                        name: "FK_FinancialOperation_ReservationPayment_OrganizationId_OriginalPaymentId_ReservationId",
                        columns: x => new { x.OrganizationId, x.OriginalPaymentId, x.ReservationId },
                        principalSchema: "booking",
                        principalTable: "ReservationPayment",
                        principalColumns: new[] { "OrganizationId", "Id", "ReservationId" });
                    table.ForeignKey(
                        name: "FK_FinancialOperation_ReservationPayment_OrganizationId_ResultPaymentId_ReservationId",
                        columns: x => new { x.OrganizationId, x.ResultPaymentId, x.ReservationId },
                        principalSchema: "booking",
                        principalTable: "ReservationPayment",
                        principalColumns: new[] { "OrganizationId", "Id", "ReservationId" });
                    table.ForeignKey(
                        name: "FK_FinancialOperation_ReservationRefund_OrganizationId_ResultRefundId_ReservationId",
                        columns: x => new { x.OrganizationId, x.ResultRefundId, x.ReservationId },
                        principalSchema: "booking",
                        principalTable: "ReservationRefund",
                        principalColumns: new[] { "OrganizationId", "Id", "ReservationId" });
                    table.ForeignKey(
                        name: "FK_FinancialOperation_Reservation_OrganizationId_ReservationId",
                        columns: x => new { x.OrganizationId, x.ReservationId },
                        principalSchema: "booking",
                        principalTable: "Reservation",
                        principalColumns: new[] { "OrganizationId", "Id" });
                });

            migrationBuilder.CreateIndex(
                name: "IX_FinancialOperation_InitiatedBy",
                schema: "finance",
                table: "FinancialOperation",
                column: "InitiatedBy");

            migrationBuilder.CreateIndex(
                name: "IX_FinancialOperation_OrganizationId_OriginalPaymentId_ReservationId",
                schema: "finance",
                table: "FinancialOperation",
                columns: new[] { "OrganizationId", "OriginalPaymentId", "ReservationId" });

            migrationBuilder.CreateIndex(
                name: "IX_FinancialOperation_OrganizationId_ReservationId_CompletedAt_Id",
                schema: "finance",
                table: "FinancialOperation",
                columns: new[] { "OrganizationId", "ReservationId", "CompletedAt", "Id" },
                descending: new[] { false, false, true, true },
                filter: "[CompletedAt] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_FinancialOperation_OrganizationId_ReservationId_CreationOrder",
                schema: "finance",
                table: "FinancialOperation",
                columns: new[] { "OrganizationId", "ReservationId", "CreationOrder" },
                descending: new[] { false, false, true });

            migrationBuilder.CreateIndex(
                name: "IX_FinancialOperation_OrganizationId_ResultCancellationId_ReservationId",
                schema: "finance",
                table: "FinancialOperation",
                columns: new[] { "OrganizationId", "ResultCancellationId", "ReservationId" });

            migrationBuilder.CreateIndex(
                name: "IX_FinancialOperation_OrganizationId_ResultPaymentId_ReservationId",
                schema: "finance",
                table: "FinancialOperation",
                columns: new[] { "OrganizationId", "ResultPaymentId", "ReservationId" });

            migrationBuilder.CreateIndex(
                name: "IX_FinancialOperation_OrganizationId_ResultRefundId_ReservationId",
                schema: "finance",
                table: "FinancialOperation",
                columns: new[] { "OrganizationId", "ResultRefundId", "ReservationId" });

            migrationBuilder.CreateIndex(
                name: "IX_FinancialOperation_ResolvedBy",
                schema: "finance",
                table: "FinancialOperation",
                column: "ResolvedBy");

            migrationBuilder.CreateIndex(
                name: "UX_FinancialOperation_ClientIdentity",
                schema: "finance",
                table: "FinancialOperation",
                columns: new[] { "OrganizationId", "ReservationId", "ClientRequestId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_FinancialOperation_PreparedReservation",
                schema: "finance",
                table: "FinancialOperation",
                columns: new[] { "OrganizationId", "ReservationId" },
                unique: true,
                filter: "[State] = 1");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "FinancialOperation",
                schema: "finance");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_ReservationRefund_OrganizationId_Id_ReservationId",
                schema: "booking",
                table: "ReservationRefund");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_ReservationCancellation_OrganizationId_Id_ReservationId",
                schema: "booking",
                table: "ReservationCancellation");
        }
    }
}
