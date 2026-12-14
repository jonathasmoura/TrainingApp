using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TraininApp.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class CompleteMultiUnitFoundation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "UnitId",
                table: "Installments",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("01900000-0000-7000-8000-000000000001"));

            migrationBuilder.AddColumn<Guid>(
                name: "HomeUnitId",
                table: "Enrollments",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("01900000-0000-7000-8000-000000000001"));

            migrationBuilder.CreateIndex(
                name: "IX_Installments_UnitId_Status_DueDate",
                table: "Installments",
                columns: new[] { "UnitId", "Status", "DueDate" });

            migrationBuilder.CreateIndex(
                name: "IX_Enrollments_HomeUnitId_Status_StartDate",
                table: "Enrollments",
                columns: new[] { "HomeUnitId", "Status", "StartDate" });

            migrationBuilder.CreateIndex(
                name: "IX_Enrollments_MemberId",
                table: "Enrollments",
                column: "MemberId",
                unique: true,
                filter: "[Status] IN (0, 3) AND [Active] = 1");

            migrationBuilder.AddForeignKey(
                name: "FK_Enrollments_AcademyUnits_HomeUnitId",
                table: "Enrollments",
                column: "HomeUnitId",
                principalTable: "AcademyUnits",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Installments_AcademyUnits_UnitId",
                table: "Installments",
                column: "UnitId",
                principalTable: "AcademyUnits",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Enrollments_AcademyUnits_HomeUnitId",
                table: "Enrollments");

            migrationBuilder.DropForeignKey(
                name: "FK_Installments_AcademyUnits_UnitId",
                table: "Installments");

            migrationBuilder.DropIndex(
                name: "IX_Installments_UnitId_Status_DueDate",
                table: "Installments");

            migrationBuilder.DropIndex(
                name: "IX_Enrollments_HomeUnitId_Status_StartDate",
                table: "Enrollments");

            migrationBuilder.DropIndex(
                name: "IX_Enrollments_MemberId",
                table: "Enrollments");

            migrationBuilder.DropColumn(
                name: "UnitId",
                table: "Installments");

            migrationBuilder.DropColumn(
                name: "HomeUnitId",
                table: "Enrollments");
        }
    }
}
