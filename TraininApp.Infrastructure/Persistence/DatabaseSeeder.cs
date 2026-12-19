using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using TraininApp.Domain.Entities;
using TraininApp.Domain.Enums;
using TraininApp.Infrastructure.Authentication;

namespace TraininApp.Infrastructure.Persistence;

public sealed class DatabaseSeeder(
	AcademyDbContext db,
	RoleManager<IdentityRole<Guid>> roleManager,
	UserManager<ApplicationUser> userManager,
	IOptions<AdminSeedOptions> adminSeedOptions)
{
	public async Task SeedAsync(CancellationToken cancellationToken = default)
	{
		if (db.Database.IsSqlServer())
			await db.Database.MigrateAsync(cancellationToken);
		else if (db.Database.IsRelational())
			await db.Database.EnsureCreatedAsync(cancellationToken);

		await SeedRolesAsync(cancellationToken);
		await SeedAdminAsync(cancellationToken);

		if (!await db.AcademyUnits.IgnoreQueryFilters().AnyAsync(u => u.Id == AcademyUnit.DefaultHeadquartersId, cancellationToken))
		{
			db.AcademyUnits.Add(new AcademyUnit(
				code: "HQ-001",
				name: "Unidade Matriz",
				taxId: "00000000000191",
				timeZoneId: "America/Sao_Paulo",
				id: AcademyUnit.DefaultHeadquartersId));
		}

		if (!await db.Plans.AnyAsync(cancellationToken))
		{
			db.Plans.AddRange(
				new Plan("Monthly Plan", 310m, 0m, 1, 5, EPlanAccessScope.SingleUnit, 0, 0m),
				new Plan("Semiannual Plan", 590m, 0m, 6, 5, EPlanAccessScope.SingleUnit, 6, 20m),
				new Plan("Annual Plan", 3200m, 0m, 12, 5, EPlanAccessScope.Network, 12, 20m));
		}

		if (!await db.Exercises.AnyAsync(cancellationToken))
		{
			db.Exercises.AddRange(
				new Exercise("Bench Press", EMuscleGroup.Chest, "Barbell", EDifficultyLevel.Beginner),
				new Exercise("Squat", EMuscleGroup.Legs, "Barbell", EDifficultyLevel.Intermediate),
				new Exercise("Low Row", EMuscleGroup.Back, "Cable", EDifficultyLevel.Beginner));
		}

		await db.SaveChangesAsync(cancellationToken);
	}

	private async Task SeedRolesAsync(CancellationToken cancellationToken)
	{
		foreach (var roleName in AppRoles.All)
		{
			cancellationToken.ThrowIfCancellationRequested();
			if (await roleManager.RoleExistsAsync(roleName)) continue;

			var result = await roleManager.CreateAsync(new IdentityRole<Guid>(roleName));
			if (!result.Succeeded)
				throw new InvalidOperationException($"Unable to seed role '{roleName}': {string.Join("; ", result.Errors.Select(error => error.Description))}");
		}
	}

	private async Task SeedAdminAsync(CancellationToken cancellationToken)
	{
		var options = adminSeedOptions.Value;
		if (!options.IsConfigured) return;

		cancellationToken.ThrowIfCancellationRequested();
		var admin = await userManager.FindByNameAsync(options.UserName);
		if (admin is null)
		{
			admin = new ApplicationUser
			{
				UserName = options.UserName.Trim(),
				Email = options.Email.Trim(),
				FirstName = options.FirstName.Trim(),
				LastName = options.LastName.Trim(),
				EmailConfirmed = true
			};
			var createResult = await userManager.CreateAsync(admin, options.Password);
			if (!createResult.Succeeded)
				throw new InvalidOperationException($"Unable to seed the Admin user: {string.Join("; ", createResult.Errors.Select(error => error.Description))}");
		}

		cancellationToken.ThrowIfCancellationRequested();
		if (!await userManager.IsInRoleAsync(admin, AppRoles.Admin))
		{
			var roleResult = await userManager.AddToRoleAsync(admin, AppRoles.Admin);
			if (!roleResult.Succeeded)
				throw new InvalidOperationException($"Unable to assign the Admin role: {string.Join("; ", roleResult.Errors.Select(error => error.Description))}");
		}
	}
}

