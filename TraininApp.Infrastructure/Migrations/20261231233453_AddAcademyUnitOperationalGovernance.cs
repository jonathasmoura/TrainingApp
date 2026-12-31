using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TraininApp.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddAcademyUnitOperationalGovernance : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<TimeOnly>(
                name: "ClosingTime",
                table: "AcademyUnits",
                type: "time",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "DefaultSessionDurationMinutes",
                table: "AcademyUnits",
                type: "int",
                nullable: false,
                defaultValue: 90);

            migrationBuilder.AddColumn<int>(
                name: "MaxSimultaneousCapacity",
                table: "AcademyUnits",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<TimeOnly>(
                name: "OpeningTime",
                table: "AcademyUnits",
                type: "time",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ClosingTime",
                table: "AcademyUnits");

            migrationBuilder.DropColumn(
                name: "DefaultSessionDurationMinutes",
                table: "AcademyUnits");

            migrationBuilder.DropColumn(
                name: "MaxSimultaneousCapacity",
                table: "AcademyUnits");

            migrationBuilder.DropColumn(
                name: "OpeningTime",
                table: "AcademyUnits");
        }
    }
}
