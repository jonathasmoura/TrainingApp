using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TraininApp.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddEnrollmentLifecycleFields : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsCancellationFee",
                table: "Installments",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateOnly>(
                name: "FrozenAt",
                table: "Enrollments",
                type: "date",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "IsCancellationFee",
                table: "Installments");

            migrationBuilder.DropColumn(
                name: "FrozenAt",
                table: "Enrollments");
        }
    }
}
