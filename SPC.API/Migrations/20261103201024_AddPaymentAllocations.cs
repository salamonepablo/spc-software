using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SPC.API.Migrations
{
    /// <inheritdoc />
    public partial class AddPaymentAllocations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsHistoricalSettlement",
                table: "Quotes",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "IsHistoricalSettlement",
                table: "Invoices",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "IsHistoricalSettlement",
                table: "InternalDebitNotes",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "IsHistoricalSettlement",
                table: "DebitNotes",
                type: "bit",
                nullable: false,
                defaultValue: false);

            // Documents existing before allocations have unknown settlement (no legacy allocation data).
            migrationBuilder.Sql("UPDATE dbo.Invoices SET IsHistoricalSettlement = 1");
            migrationBuilder.Sql("UPDATE dbo.DebitNotes SET IsHistoricalSettlement = 1");
            migrationBuilder.Sql("UPDATE dbo.Quotes SET IsHistoricalSettlement = 1");
            migrationBuilder.Sql("UPDATE dbo.InternalDebitNotes SET IsHistoricalSettlement = 1");

            migrationBuilder.CreateTable(
                name: "PaymentAllocations",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    PaymentId = table.Column<int>(type: "int", nullable: false),
                    DocumentKind = table.Column<int>(type: "int", nullable: false),
                    InvoiceId = table.Column<int>(type: "int", nullable: true),
                    DebitNoteId = table.Column<int>(type: "int", nullable: true),
                    QuoteId = table.Column<int>(type: "int", nullable: true),
                    InternalDebitNoteId = table.Column<int>(type: "int", nullable: true),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    AllocatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    IsReversed = table.Column<bool>(type: "bit", nullable: false),
                    ReversedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ReversalReason = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PaymentAllocations", x => x.Id);
                    table.CheckConstraint("CK_PaymentAllocations_Amount_Positive", "[Amount] > 0");
                    table.CheckConstraint("CK_PaymentAllocations_SingleDocument", "([DocumentKind] = 1 AND [InvoiceId] IS NOT NULL AND [DebitNoteId] IS NULL AND [QuoteId] IS NULL AND [InternalDebitNoteId] IS NULL) OR ([DocumentKind] = 2 AND [DebitNoteId] IS NOT NULL AND [InvoiceId] IS NULL AND [QuoteId] IS NULL AND [InternalDebitNoteId] IS NULL) OR ([DocumentKind] = 3 AND [QuoteId] IS NOT NULL AND [InvoiceId] IS NULL AND [DebitNoteId] IS NULL AND [InternalDebitNoteId] IS NULL) OR ([DocumentKind] = 4 AND [InternalDebitNoteId] IS NOT NULL AND [InvoiceId] IS NULL AND [DebitNoteId] IS NULL AND [QuoteId] IS NULL)");
                    table.ForeignKey(
                        name: "FK_PaymentAllocations_DebitNotes_DebitNoteId",
                        column: x => x.DebitNoteId,
                        principalTable: "DebitNotes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PaymentAllocations_InternalDebitNotes_InternalDebitNoteId",
                        column: x => x.InternalDebitNoteId,
                        principalTable: "InternalDebitNotes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PaymentAllocations_Invoices_InvoiceId",
                        column: x => x.InvoiceId,
                        principalTable: "Invoices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PaymentAllocations_Payments_PaymentId",
                        column: x => x.PaymentId,
                        principalTable: "Payments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PaymentAllocations_Quotes_QuoteId",
                        column: x => x.QuoteId,
                        principalTable: "Quotes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PaymentAllocations_DebitNoteId",
                table: "PaymentAllocations",
                column: "DebitNoteId");

            migrationBuilder.CreateIndex(
                name: "IX_PaymentAllocations_InternalDebitNoteId",
                table: "PaymentAllocations",
                column: "InternalDebitNoteId");

            migrationBuilder.CreateIndex(
                name: "IX_PaymentAllocations_InvoiceId",
                table: "PaymentAllocations",
                column: "InvoiceId");

            migrationBuilder.CreateIndex(
                name: "IX_PaymentAllocations_PaymentId",
                table: "PaymentAllocations",
                column: "PaymentId");

            migrationBuilder.CreateIndex(
                name: "IX_PaymentAllocations_QuoteId",
                table: "PaymentAllocations",
                column: "QuoteId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PaymentAllocations");

            migrationBuilder.DropColumn(
                name: "IsHistoricalSettlement",
                table: "Quotes");

            migrationBuilder.DropColumn(
                name: "IsHistoricalSettlement",
                table: "Invoices");

            migrationBuilder.DropColumn(
                name: "IsHistoricalSettlement",
                table: "InternalDebitNotes");

            migrationBuilder.DropColumn(
                name: "IsHistoricalSettlement",
                table: "DebitNotes");
        }
    }
}
