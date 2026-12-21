using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TraininApp.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddPaymentOutboxDeadLetter : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_PaymentOutboxMessages_ProcessedAtUtc_NextAttemptAtUtc_ClaimedAtUtc_CreatedAtUtc",
                table: "PaymentOutboxMessages");

            migrationBuilder.AddColumn<DateTime>(
                name: "DeadLetteredAtUtc",
                table: "PaymentOutboxMessages",
                type: "datetime2",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_PaymentOutboxMessages_ProcessedAtUtc_DeadLetteredAtUtc_NextAttemptAtUtc_ClaimedAtUtc_CreatedAtUtc",
                table: "PaymentOutboxMessages",
                columns: new[] { "ProcessedAtUtc", "DeadLetteredAtUtc", "NextAttemptAtUtc", "ClaimedAtUtc", "CreatedAtUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_PaymentOutboxMessages_ProcessedAtUtc_DeadLetteredAtUtc_NextAttemptAtUtc_ClaimedAtUtc_CreatedAtUtc",
                table: "PaymentOutboxMessages");

            migrationBuilder.DropColumn(
                name: "DeadLetteredAtUtc",
                table: "PaymentOutboxMessages");

            migrationBuilder.CreateIndex(
                name: "IX_PaymentOutboxMessages_ProcessedAtUtc_NextAttemptAtUtc_ClaimedAtUtc_CreatedAtUtc",
                table: "PaymentOutboxMessages",
                columns: new[] { "ProcessedAtUtc", "NextAttemptAtUtc", "ClaimedAtUtc", "CreatedAtUtc" });
        }
    }
}
