using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TraininApp.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class HardenSoftDeleteAndRestrictBehaviors : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Installments_Enrollments_EnrollmentId",
                table: "Installments");

            migrationBuilder.DropForeignKey(
                name: "FK_Members_AspNetUsers_UserId",
                table: "Members");

            migrationBuilder.DropForeignKey(
                name: "FK_Professionals_AspNetUsers_UserId",
                table: "Professionals");

            migrationBuilder.DropForeignKey(
                name: "FK_WorkoutItems_WorkoutPlans_WorkoutPlanId",
                table: "WorkoutItems");

            migrationBuilder.DropIndex(
                name: "IX_Professionals_LicenseNumber",
                table: "Professionals");

            migrationBuilder.DropIndex(
                name: "IX_Professionals_TaxId",
                table: "Professionals");

            migrationBuilder.DropIndex(
                name: "IX_Professionals_UserId",
                table: "Professionals");

            migrationBuilder.DropIndex(
                name: "IX_Plans_Name",
                table: "Plans");

            migrationBuilder.DropIndex(
                name: "IX_Members_TaxId",
                table: "Members");

            migrationBuilder.DropIndex(
                name: "IX_Members_UserId",
                table: "Members");

            migrationBuilder.DropIndex(
                name: "IX_Exercises_Name",
                table: "Exercises");

            migrationBuilder.CreateIndex(
                name: "IX_Professionals_LicenseNumber",
                table: "Professionals",
                column: "LicenseNumber",
                unique: true,
                filter: "[Active] = 1");

            migrationBuilder.CreateIndex(
                name: "IX_Professionals_TaxId",
                table: "Professionals",
                column: "TaxId",
                unique: true,
                filter: "[Active] = 1");

            migrationBuilder.CreateIndex(
                name: "IX_Professionals_UserId",
                table: "Professionals",
                column: "UserId",
                unique: true,
                filter: "[Active] = 1");

            migrationBuilder.CreateIndex(
                name: "IX_Plans_Name",
                table: "Plans",
                column: "Name",
                unique: true,
                filter: "[Active] = 1");

            migrationBuilder.CreateIndex(
                name: "IX_Members_TaxId",
                table: "Members",
                column: "TaxId",
                unique: true,
                filter: "[Active] = 1");

            migrationBuilder.CreateIndex(
                name: "IX_Members_UserId",
                table: "Members",
                column: "UserId",
                unique: true,
                filter: "[Active] = 1");

            migrationBuilder.CreateIndex(
                name: "IX_Exercises_Name",
                table: "Exercises",
                column: "Name",
                unique: true,
                filter: "[Active] = 1");

            migrationBuilder.AddForeignKey(
                name: "FK_Installments_Enrollments_EnrollmentId",
                table: "Installments",
                column: "EnrollmentId",
                principalTable: "Enrollments",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Members_AspNetUsers_UserId",
                table: "Members",
                column: "UserId",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Professionals_AspNetUsers_UserId",
                table: "Professionals",
                column: "UserId",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_WorkoutItems_WorkoutPlans_WorkoutPlanId",
                table: "WorkoutItems",
                column: "WorkoutPlanId",
                principalTable: "WorkoutPlans",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Installments_Enrollments_EnrollmentId",
                table: "Installments");

            migrationBuilder.DropForeignKey(
                name: "FK_Members_AspNetUsers_UserId",
                table: "Members");

            migrationBuilder.DropForeignKey(
                name: "FK_Professionals_AspNetUsers_UserId",
                table: "Professionals");

            migrationBuilder.DropForeignKey(
                name: "FK_WorkoutItems_WorkoutPlans_WorkoutPlanId",
                table: "WorkoutItems");

            migrationBuilder.DropIndex(
                name: "IX_Professionals_LicenseNumber",
                table: "Professionals");

            migrationBuilder.DropIndex(
                name: "IX_Professionals_TaxId",
                table: "Professionals");

            migrationBuilder.DropIndex(
                name: "IX_Professionals_UserId",
                table: "Professionals");

            migrationBuilder.DropIndex(
                name: "IX_Plans_Name",
                table: "Plans");

            migrationBuilder.DropIndex(
                name: "IX_Members_TaxId",
                table: "Members");

            migrationBuilder.DropIndex(
                name: "IX_Members_UserId",
                table: "Members");

            migrationBuilder.DropIndex(
                name: "IX_Exercises_Name",
                table: "Exercises");

            migrationBuilder.CreateIndex(
                name: "IX_Professionals_LicenseNumber",
                table: "Professionals",
                column: "LicenseNumber",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Professionals_TaxId",
                table: "Professionals",
                column: "TaxId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Professionals_UserId",
                table: "Professionals",
                column: "UserId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Plans_Name",
                table: "Plans",
                column: "Name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Members_TaxId",
                table: "Members",
                column: "TaxId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Members_UserId",
                table: "Members",
                column: "UserId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Exercises_Name",
                table: "Exercises",
                column: "Name",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_Installments_Enrollments_EnrollmentId",
                table: "Installments",
                column: "EnrollmentId",
                principalTable: "Enrollments",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_Members_AspNetUsers_UserId",
                table: "Members",
                column: "UserId",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_Professionals_AspNetUsers_UserId",
                table: "Professionals",
                column: "UserId",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_WorkoutItems_WorkoutPlans_WorkoutPlanId",
                table: "WorkoutItems",
                column: "WorkoutPlanId",
                principalTable: "WorkoutPlans",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }
    }
}
