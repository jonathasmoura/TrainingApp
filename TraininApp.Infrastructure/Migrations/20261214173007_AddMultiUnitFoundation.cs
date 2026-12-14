using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TraininApp.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddMultiUnitFoundation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "AccessScope",
                table: "Plans",
                type: "int",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<decimal>(
                name: "CancellationFeePercentage",
                table: "Plans",
                type: "decimal(18,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<int>(
                name: "LockInMonths",
                table: "Plans",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<Guid>(
                name: "HomeUnitId",
                table: "Members",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("01900000-0000-7000-8000-000000000001"));

            migrationBuilder.CreateTable(
                name: "AcademyUnits",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Code = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Name = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    TaxId = table.Column<string>(type: "nvarchar(14)", maxLength: 14, nullable: false),
                    TimeZoneId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    Active = table.Column<bool>(type: "bit", nullable: false, defaultValue: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AcademyUnits", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Members_HomeUnitId",
                table: "Members",
                column: "HomeUnitId");

            migrationBuilder.CreateIndex(
                name: "IX_AcademyUnits_Code",
                table: "AcademyUnits",
                column: "Code",
                unique: true,
                filter: "[Active] = 1");

            migrationBuilder.CreateIndex(
                name: "IX_AcademyUnits_TaxId",
                table: "AcademyUnits",
                column: "TaxId",
                unique: true,
                filter: "[Active] = 1");

            migrationBuilder.AddForeignKey(
                name: "FK_Members_AcademyUnits_HomeUnitId",
                table: "Members",
                column: "HomeUnitId",
                principalTable: "AcademyUnits",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Members_AcademyUnits_HomeUnitId",
                table: "Members");

            migrationBuilder.DropTable(
                name: "AcademyUnits");

            migrationBuilder.DropIndex(
                name: "IX_Members_HomeUnitId",
                table: "Members");

            migrationBuilder.DropColumn(
                name: "AccessScope",
                table: "Plans");

            migrationBuilder.DropColumn(
                name: "CancellationFeePercentage",
                table: "Plans");

            migrationBuilder.DropColumn(
                name: "LockInMonths",
                table: "Plans");

            migrationBuilder.DropColumn(
                name: "HomeUnitId",
                table: "Members");
        }
    }
}
