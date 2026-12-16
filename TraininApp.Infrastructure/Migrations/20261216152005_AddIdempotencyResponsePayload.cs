using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TraininApp.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddIdempotencyResponsePayload : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ResponsePayloadJson",
                table: "IdempotencyRecords",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "StatusCode",
                table: "IdempotencyRecords",
                type: "int",
                nullable: false,
                defaultValue: 200);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ResponsePayloadJson",
                table: "IdempotencyRecords");

            migrationBuilder.DropColumn(
                name: "StatusCode",
                table: "IdempotencyRecords");
        }
    }
}
