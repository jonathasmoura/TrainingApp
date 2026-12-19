using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TraininApp.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddUnitCheckIns : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "UnitCheckIns",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UnitId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    MemberId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EnrollmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CheckedInAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    LocalDate = table.Column<DateOnly>(type: "date", nullable: false),
                    AuthorizedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    Active = table.Column<bool>(type: "bit", nullable: false, defaultValue: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UnitCheckIns", x => x.Id);
                    table.ForeignKey(
                        name: "FK_UnitCheckIns_AcademyUnits_UnitId",
                        column: x => x.UnitId,
                        principalTable: "AcademyUnits",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_UnitCheckIns_Enrollments_EnrollmentId",
                        column: x => x.EnrollmentId,
                        principalTable: "Enrollments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_UnitCheckIns_Members_MemberId",
                        column: x => x.MemberId,
                        principalTable: "Members",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_UnitCheckIns_EnrollmentId",
                table: "UnitCheckIns",
                column: "EnrollmentId");

            migrationBuilder.CreateIndex(
                name: "IX_UnitCheckIns_MemberId_CheckedInAtUtc",
                table: "UnitCheckIns",
                columns: new[] { "MemberId", "CheckedInAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_UnitCheckIns_UnitId_CheckedInAtUtc_Id",
                table: "UnitCheckIns",
                columns: new[] { "UnitId", "CheckedInAtUtc", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_UnitCheckIns_UnitId_MemberId_LocalDate",
                table: "UnitCheckIns",
                columns: new[] { "UnitId", "MemberId", "LocalDate" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "UnitCheckIns");
        }
    }
}
