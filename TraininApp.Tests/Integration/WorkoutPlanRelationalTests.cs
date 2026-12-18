using TraininApp.Application.Exceptions;
using TraininApp.Domain.Entities;
using TraininApp.Domain.Enums;
using TraininApp.Infrastructure.Persistence;
using Xunit;

namespace TraininApp.Tests.Integration;

public sealed class WorkoutPlanRelationalTests
{
	[Fact]
	public async Task DatabaseFilteredUniqueIndex_PreventsTwoActiveWorkoutPlansForSameMember()
	{
		await using var relationalFactory = await SqliteRelationalDbContextFactory.CreateAsync();

		var memberUserId = Guid.CreateVersion7();
		var professionalUserId = Guid.CreateVersion7();

		var member = new Member(memberUserId, "Aluno Relacional", "REL-1234567890", new DateOnly(1991, 2, 2));
		var professional = new Professional(professionalUserId, "Prof Relacional", "PRF-1234567890", "CREF-999999", new DateOnly(1985, 5, 15), "Força");
		var exercise = new Exercise("Remada Curvada", EMuscleGroup.Back, "Barra", EDifficultyLevel.Intermediate);
		var startDate = new DateOnly(2026, 12, 17);
		var utcNow = new DateTime(2026, 12, 17, 14, 0, 0, DateTimeKind.Utc);


		await using (var seedDb = relationalFactory.CreateContext())
		{

			seedDb.AcademyUnits.Add(new AcademyUnit(
						"HQ",
						"Matriz",
						"00000000000191",
						"America/Sao_Paulo",
						AcademyUnit.DefaultHeadquartersId));

			seedDb.Users.AddRange(
				new ApplicationUser
				{
					Id = memberUserId,
					UserName = $"member-{memberUserId:N}@traininapp.local",
					NormalizedUserName = $"MEMBER-{memberUserId:N}@TRAININAPP.LOCAL",
					Email = $"member-{memberUserId:N}@traininapp.local",
					NormalizedEmail = $"MEMBER-{memberUserId:N}@TRAININAPP.LOCAL",
					SecurityStamp = Guid.NewGuid().ToString()
				},
				new ApplicationUser
				{
					Id = professionalUserId,
					UserName = $"prof-{professionalUserId:N}@traininapp.local",
					NormalizedUserName = $"PROF-{professionalUserId:N}@TRAININAPP.LOCAL",
					Email = $"prof-{professionalUserId:N}@traininapp.local",
					NormalizedEmail = $"PROF-{professionalUserId:N}@TRAININAPP.LOCAL",
					SecurityStamp = Guid.NewGuid().ToString()
				});

			seedDb.Members.Add(member);
			seedDb.Professionals.Add(professional);
			seedDb.Exercises.Add(exercise);
			await seedDb.SaveChangesAsync();
		}

		await using (var db1 = relationalFactory.CreateContext())
		{
			var plan1 = new WorkoutPlan(member.Id, professional.Id, "Ficha 1", startDate, startDate.AddDays(30), version: 1, utcNow: utcNow);
			plan1.AddItem(exercise.Id, "A", 1, 4, 10, 40m, 60, utcNow: utcNow);
			db1.WorkoutPlans.Add(plan1);
			await db1.SaveChangesAsync();
		}

		await using (var db2 = relationalFactory.CreateContext())
		{
			var plan2 = new WorkoutPlan(member.Id, professional.Id, "Ficha 2 Concorrente", startDate, startDate.AddDays(30), version: 2, utcNow: utcNow);
			plan2.AddItem(exercise.Id, "A", 1, 4, 12, 45m, 60, utcNow: utcNow);
			db2.WorkoutPlans.Add(plan2);

			await Assert.ThrowsAsync<UniqueConstraintViolationException>(() => db2.SaveChangesAsync());
		}
	}

	[Fact]
	public async Task DatabaseCompositeUniqueIndex_PreventsDuplicateVersionForSameMember()
	{
		await using var relationalFactory = await SqliteRelationalDbContextFactory.CreateAsync();

		var memberUserId = Guid.CreateVersion7();
		var professionalUserId = Guid.CreateVersion7();
		var member = new Member(memberUserId, "Aluno Versão", "VER-1234567890", new DateOnly(1991, 2, 2));
		var professional = new Professional(professionalUserId, "Prof Versão", "PRV-1234567890", "CREF-888888", new DateOnly(2028, 5, 15), "Força");
		var exercise = new Exercise("Puxada Frontal", EMuscleGroup.Back, "Polia", EDifficultyLevel.Beginner);
		var startDate = new DateOnly(2026, 12, 17);
		var utcNow = new DateTime(2026, 12, 17, 14, 0, 0, DateTimeKind.Utc);

		await using (var seedDb = relationalFactory.CreateContext())
		{
			seedDb.AcademyUnits.Add(new AcademyUnit("HQ", "Matriz", "00000000000191", "America/Sao_Paulo", AcademyUnit.DefaultHeadquartersId));
			seedDb.Users.AddRange(
				new ApplicationUser { Id = memberUserId, UserName = $"m-{memberUserId:N}@t.local", NormalizedUserName = $"M-{memberUserId:N}@T.LOCAL", Email = $"m-{memberUserId:N}@t.local", NormalizedEmail = $"M-{memberUserId:N}@T.LOCAL", SecurityStamp = Guid.NewGuid().ToString() },
				new ApplicationUser { Id = professionalUserId, UserName = $"p-{professionalUserId:N}@t.local", NormalizedUserName = $"P-{professionalUserId:N}@T.LOCAL", Email = $"p-{professionalUserId:N}@t.local", NormalizedEmail = $"P-{professionalUserId:N}@T.LOCAL", SecurityStamp = Guid.NewGuid().ToString() });
			seedDb.Members.Add(member);
			seedDb.Professionals.Add(professional);
			seedDb.Exercises.Add(exercise);
			await seedDb.SaveChangesAsync();
		}

		await using (var db1 = relationalFactory.CreateContext())
		{
			var plan1 = new WorkoutPlan(member.Id, professional.Id, "Ficha 1", startDate, startDate.AddDays(30), version: 1, utcNow: utcNow);
			plan1.AddItem(exercise.Id, "A", 1, 3, 12, 30m, 60, utcNow: utcNow);
			plan1.Close(utcNow);
			db1.WorkoutPlans.Add(plan1);
			await db1.SaveChangesAsync();
		}

		await using (var db2 = relationalFactory.CreateContext())
		{
			var duplicateVersionPlan = new WorkoutPlan(member.Id, professional.Id, "Ficha Duplicada v1", startDate, startDate.AddDays(30), version: 1, utcNow: utcNow);
			duplicateVersionPlan.AddItem(exercise.Id, "A", 1, 3, 12, 30m, 60, utcNow: utcNow);
			db2.WorkoutPlans.Add(duplicateVersionPlan);

			await Assert.ThrowsAsync<UniqueConstraintViolationException>(() => db2.SaveChangesAsync());
		}
	}
}