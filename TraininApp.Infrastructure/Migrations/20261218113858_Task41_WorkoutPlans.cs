using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TraininApp.Infrastructure.Migrations
{
	/// <inheritdoc />
	public partial class Task41_WorkoutPlans : Migration
	{
		/// <inheritdoc />
		protected override void Up(MigrationBuilder migrationBuilder)
		{
			migrationBuilder.DropIndex(
				name: "IX_WorkoutItems_WorkoutPlanId",
				table: "WorkoutItems");

			migrationBuilder.AlterColumn<string>(
				name: "Goal",
				table: "WorkoutPlans",
				type: "nvarchar(200)",
				maxLength: 200,
				nullable: false,
				oldClrType: typeof(string),
				oldType: "nvarchar(max)");

			migrationBuilder.AddColumn<DateTime>(
				name: "ClosedAt",
				table: "WorkoutPlans",
				type: "datetime2",
				nullable: true);

			migrationBuilder.AddColumn<string>(
				name: "Notes",
				table: "WorkoutPlans",
				type: "nvarchar(1000)",
				maxLength: 1000,
				nullable: true);

			migrationBuilder.AddColumn<byte[]>(
				name: "RowVersion",
				table: "WorkoutPlans",
				type: "rowversion",
				rowVersion: true,
				nullable: false,
				defaultValue: new byte[0]);

			migrationBuilder.AddColumn<int>(
				name: "Status",
				table: "WorkoutPlans",
				type: "int",
				nullable: false,
				defaultValue: 0);

			migrationBuilder.AddColumn<int>(
				name: "Version",
				table: "WorkoutPlans",
				type: "int",
				nullable: false,
				defaultValue: 1);

			migrationBuilder.AlterColumn<string>(
				name: "Split",
				table: "WorkoutItems",
				type: "nvarchar(30)",
				maxLength: 30,
				nullable: false,
				oldClrType: typeof(string),
				oldType: "nvarchar(max)");

			migrationBuilder.AddColumn<string>(
				name: "Notes",
				table: "WorkoutItems",
				type: "nvarchar(300)",
				maxLength: 300,
				nullable: true);

			migrationBuilder.AddColumn<int>(
				name: "Order",
				table: "WorkoutItems",
				type: "int",
				nullable: false,
				defaultValue: 1);

			migrationBuilder.AddColumn<decimal>(
				name: "Weight",
				table: "WorkoutItems",
				type: "decimal(10,2)",
				precision: 10,
				scale: 2,
				nullable: true);

			migrationBuilder.CreateIndex(
				name: "IX_WorkoutPlans_MemberId_Active",
				table: "WorkoutPlans",
				column: "MemberId",
				unique: true,
				filter: "[Status] = 0 AND [Active] = 1");

			migrationBuilder.CreateIndex(
				name: "IX_WorkoutPlans_MemberId_Version",
				table: "WorkoutPlans",
				columns: new[] { "MemberId", "Version" },
				unique: true,
				filter: "[Active] = 1");

			migrationBuilder.CreateIndex(
				name: "IX_WorkoutPlans_ProfessionalId",
				table: "WorkoutPlans",
				column: "ProfessionalId");

			migrationBuilder.CreateIndex(
				name: "IX_WorkoutItems_ExerciseId",
				table: "WorkoutItems",
				column: "ExerciseId");

			migrationBuilder.CreateIndex(
				name: "IX_WorkoutItems_WorkoutPlanId_Split_Order",
				table: "WorkoutItems",
				columns: new[] { "WorkoutPlanId", "Split", "Order" });

			migrationBuilder.AddForeignKey(
				name: "FK_WorkoutItems_Exercises_ExerciseId",
				table: "WorkoutItems",
				column: "ExerciseId",
				principalTable: "Exercises",
				principalColumn: "Id",
				onDelete: ReferentialAction.Restrict);

			migrationBuilder.AddForeignKey(
				name: "FK_WorkoutPlans_Members_MemberId",
				table: "WorkoutPlans",
				column: "MemberId",
				principalTable: "Members",
				principalColumn: "Id",
				onDelete: ReferentialAction.Restrict);

			migrationBuilder.AddForeignKey(
				name: "FK_WorkoutPlans_Professionals_ProfessionalId",
				table: "WorkoutPlans",
				column: "ProfessionalId",
				principalTable: "Professionals",
				principalColumn: "Id",
				onDelete: ReferentialAction.Restrict);
		}

		/// <inheritdoc />
		protected override void Down(MigrationBuilder migrationBuilder)
		{
			migrationBuilder.DropForeignKey(
				name: "FK_WorkoutItems_Exercises_ExerciseId",
				table: "WorkoutItems");

			migrationBuilder.DropForeignKey(
				name: "FK_WorkoutPlans_Members_MemberId",
				table: "WorkoutPlans");

			migrationBuilder.DropForeignKey(
				name: "FK_WorkoutPlans_Professionals_ProfessionalId",
				table: "WorkoutPlans");

			migrationBuilder.DropIndex(
				name: "IX_WorkoutPlans_MemberId_Active",
				table: "WorkoutPlans");

			migrationBuilder.DropIndex(
				name: "IX_WorkoutPlans_MemberId_Version",
				table: "WorkoutPlans");

			migrationBuilder.DropIndex(
				name: "IX_WorkoutPlans_ProfessionalId",
				table: "WorkoutPlans");

			migrationBuilder.DropIndex(
				name: "IX_WorkoutItems_ExerciseId",
				table: "WorkoutItems");

			migrationBuilder.DropIndex(
				name: "IX_WorkoutItems_WorkoutPlanId_Split_Order",
				table: "WorkoutItems");

			migrationBuilder.DropColumn(
				name: "ClosedAt",
				table: "WorkoutPlans");

			migrationBuilder.DropColumn(
				name: "Notes",
				table: "WorkoutPlans");

			migrationBuilder.DropColumn(
				name: "RowVersion",
				table: "WorkoutPlans");

			migrationBuilder.DropColumn(
				name: "Status",
				table: "WorkoutPlans");

			migrationBuilder.DropColumn(
				name: "Version",
				table: "WorkoutPlans");

			migrationBuilder.DropColumn(
				name: "Notes",
				table: "WorkoutItems");

			migrationBuilder.DropColumn(
				name: "Order",
				table: "WorkoutItems");

			migrationBuilder.DropColumn(
				name: "Weight",
				table: "WorkoutItems");

			migrationBuilder.AlterColumn<string>(
				name: "Goal",
				table: "WorkoutPlans",
				type: "nvarchar(max)",
				nullable: false,
				oldClrType: typeof(string),
				oldType: "nvarchar(200)",
				oldMaxLength: 200);

			migrationBuilder.AlterColumn<string>(
				name: "Split",
				table: "WorkoutItems",
				type: "nvarchar(max)",
				nullable: false,
				oldClrType: typeof(string),
				oldType: "nvarchar(30)",
				oldMaxLength: 30);

			migrationBuilder.CreateIndex(
				name: "IX_WorkoutItems_WorkoutPlanId",
				table: "WorkoutItems",
				column: "WorkoutPlanId");
		}
	}
}
