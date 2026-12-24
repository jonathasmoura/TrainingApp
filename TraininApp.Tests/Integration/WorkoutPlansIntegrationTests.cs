using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using TraininApp.Domain.Entities;
using TraininApp.Domain.Enums;
using TraininApp.Domain.ValueObjects;
using TraininApp.Infrastructure.Persistence;
using Xunit;

namespace TraininApp.Tests.Integration;

public sealed class WorkoutPlansIntegrationTests(CustomWebApplicationFactory factory) : IClassFixture<CustomWebApplicationFactory>
{
	[Fact]
	public async Task CreateWorkoutPlan_WithActiveEnrollment_CreatesVersion1AndTimelineEntry()
	{
		var (member, professional, exerciseA, exerciseB) = await SeedEligibleMemberProfessionalAndExercisesAsync();
		var startDate = DateOnly.FromDateTime(DateTime.UtcNow);

		using var professionalClient = CreateClientForRole("Professional", professional.UserId);
		var payload = JsonSerializer.Serialize(new
		{
			memberId = member.Id,
			professionalId = professional.Id,
			goal = "Hipertrofia Geral",
			notes = "Foco em execução controlada",
			startDate = startDate.ToString("yyyy-MM-dd"),
			expirationDate = startDate.AddDays(60).ToString("yyyy-MM-dd"),
			items = new[]
			{
				new { exerciseId = exerciseB.Id, split = "A", order = 2, sets = 3, repetitions = 12, weight = (decimal?)25.5m, restSeconds = 60, notes = "Sem pausa" },
				new { exerciseId = exerciseA.Id, split = "A", order = 1, sets = 4, repetitions = 10, weight = (decimal?)40m, restSeconds = 90, notes = "Carga progressiva" }
			}
		});

		using var response = await professionalClient.PostAsync("/api/v1/workout-plans", Json(payload));
		Assert.Equal(HttpStatusCode.Created, response.StatusCode);

		using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
		var root = doc.RootElement;
		var workoutPlanId = root.GetProperty("id").GetGuid();
		Assert.NotEqual(Guid.Empty, workoutPlanId);
		Assert.Equal(1, root.GetProperty("version").GetInt32());
		Assert.Equal((int)EWorkoutPlanStatus.Active, root.GetProperty("status").GetInt32());
		Assert.False(root.GetProperty("isExpired").GetBoolean());

		var items = root.GetProperty("items").EnumerateArray().ToList();
		Assert.Equal(2, items.Count);
		Assert.Equal(exerciseA.Id, items[0].GetProperty("exerciseId").GetGuid());
		Assert.Equal(1, items[0].GetProperty("order").GetInt32());
		Assert.Equal(40m, items[0].GetProperty("weight").GetDecimal());

		using var scope = factory.Services.CreateScope();
		var db = scope.ServiceProvider.GetRequiredService<AcademyDbContext>();
		var hasTimeline = await EntityFrameworkQueryableExtensions.AnyAsync(
			db.TimelineEntries,
			t => t.MemberId == member.Id &&
				 t.ProfessionalId == professional.Id &&
				 t.RelatedEntityId == workoutPlanId &&
				 t.EventType == "WorkoutPlanCreated");
		Assert.True(hasTimeline);
	}

	[Fact]
	public async Task CreateWorkoutPlan_WhenEnrollmentIsFrozenOrClosedOrMissing_ReturnsUnprocessableEntity()
	{
		var (frozenMember, professional, exerciseA, _) = await SeedEligibleMemberProfessionalAndExercisesAsync(freezeEnrollment: true);
		var memberWithoutEnrollment = new Member(Guid.CreateVersion7(), "Sem Matrícula", $"NOE-{Guid.NewGuid():N}"[..14], new DateOnly(1994, 4, 4));
		memberWithoutEnrollment.SignParQ(DateTime.UtcNow);

		using (var scope = factory.Services.CreateScope())
		{
			var db = scope.ServiceProvider.GetRequiredService<AcademyDbContext>();
			db.Members.Add(memberWithoutEnrollment);
			await db.SaveChangesAsync();
		}

		var startDate = DateOnly.FromDateTime(DateTime.UtcNow);
		using var adminClient = CreateClientForRole("Admin");

		var frozenPayload = JsonSerializer.Serialize(new
		{
			memberId = frozenMember.Id,
			professionalId = professional.Id,
			goal = "Treino Bloqueado",
			startDate = startDate.ToString("yyyy-MM-dd"),
			expirationDate = startDate.AddDays(30).ToString("yyyy-MM-dd"),
			items = new[] { new { exerciseId = exerciseA.Id, split = "A", order = 1, sets = 3, repetitions = 10, weight = (decimal?)15m, restSeconds = 60 } }
		});

		using var frozenResponse = await adminClient.PostAsync("/api/v1/workout-plans", Json(frozenPayload));
		Assert.Equal(HttpStatusCode.UnprocessableEntity, frozenResponse.StatusCode);

		var noEnrollmentPayload = JsonSerializer.Serialize(new
		{
			memberId = memberWithoutEnrollment.Id,
			professionalId = professional.Id,
			goal = "Treino Sem Matrícula",
			startDate = startDate.ToString("yyyy-MM-dd"),
			expirationDate = startDate.AddDays(30).ToString("yyyy-MM-dd"),
			items = new[] { new { exerciseId = exerciseA.Id, split = "A", order = 1, sets = 3, repetitions = 10, weight = (decimal?)15m, restSeconds = 60 } }
		});

		using var noEnrollmentResponse = await adminClient.PostAsync("/api/v1/workout-plans", Json(noEnrollmentPayload));
		Assert.Equal(HttpStatusCode.UnprocessableEntity, noEnrollmentResponse.StatusCode);
	}

	[Fact]
	public async Task PrescribeSecondWorkoutPlan_SupersedesPreviousAndPreservesImmutableHistory()
	{
		var (member, professional, exerciseA, exerciseB) = await SeedEligibleMemberProfessionalAndExercisesAsync();
		var startDate = DateOnly.FromDateTime(DateTime.UtcNow);
		using var professionalClient = CreateClientForRole("Professional", professional.UserId);

		var firstPayload = JsonSerializer.Serialize(new
		{
			memberId = member.Id,
			professionalId = professional.Id,
			goal = "Adaptação Fase 1",
			startDate = startDate.ToString("yyyy-MM-dd"),
			expirationDate = startDate.AddDays(30).ToString("yyyy-MM-dd"),
			items = new[] { new { exerciseId = exerciseA.Id, split = "A", order = 1, sets = 3, repetitions = 15, weight = (decimal?)20m, restSeconds = 60 } }
		});

		using var firstResp = await professionalClient.PostAsync("/api/v1/workout-plans", Json(firstPayload));
		Assert.Equal(HttpStatusCode.Created, firstResp.StatusCode);
		using var firstDoc = JsonDocument.Parse(await firstResp.Content.ReadAsStringAsync());
		var firstPlanId = firstDoc.RootElement.GetProperty("id").GetGuid();

		var secondPayload = JsonSerializer.Serialize(new
		{
			memberId = member.Id,
			professionalId = professional.Id,
			goal = "Hipertrofia Fase 2",
			startDate = startDate.ToString("yyyy-MM-dd"),
			expirationDate = startDate.AddDays(60).ToString("yyyy-MM-dd"),
			items = new[] { new { exerciseId = exerciseB.Id, split = "A", order = 1, sets = 4, repetitions = 8, weight = (decimal?)50m, restSeconds = 90 } }
		});

		using var secondResp = await professionalClient.PostAsync("/api/v1/workout-plans", Json(secondPayload));
		Assert.Equal(HttpStatusCode.Created, secondResp.StatusCode);
		using var secondDoc = JsonDocument.Parse(await secondResp.Content.ReadAsStringAsync());
		var secondPlanId = secondDoc.RootElement.GetProperty("id").GetGuid();
		Assert.Equal(2, secondDoc.RootElement.GetProperty("version").GetInt32());

		using var memberClient = CreateClientForRole("Member", member.UserId);
		using var activeResp = await memberClient.GetAsync($"/api/v1/workout-plans/member/{member.Id}/active");
		Assert.Equal(HttpStatusCode.OK, activeResp.StatusCode);
		using var activeDoc = JsonDocument.Parse(await activeResp.Content.ReadAsStringAsync());
		Assert.Equal(secondPlanId, activeDoc.RootElement.GetProperty("id").GetGuid());
		Assert.Equal(2, activeDoc.RootElement.GetProperty("version").GetInt32());

		using var historyResp = await memberClient.GetAsync($"/api/v1/workout-plans/member/{member.Id}/history?page=1&pageSize=10");
		Assert.Equal(HttpStatusCode.OK, historyResp.StatusCode);
		using var historyDoc = JsonDocument.Parse(await historyResp.Content.ReadAsStringAsync());
		var historyItems = historyDoc.RootElement.GetProperty("items").EnumerateArray().ToList();
		Assert.Equal(2, historyItems.Count);
		Assert.Equal(secondPlanId, historyItems[0].GetProperty("id").GetGuid());
		Assert.Equal((int)EWorkoutPlanStatus.Active, historyItems[0].GetProperty("status").GetInt32());
		Assert.Equal(firstPlanId, historyItems[1].GetProperty("id").GetGuid());
		Assert.Equal((int)EWorkoutPlanStatus.Superseded, historyItems[1].GetProperty("status").GetInt32());

		using var adminClient = CreateClientForRole("Admin");
		using var mutateSupersededResp = await adminClient.PutAsync($"/api/v1/workout-plans/{firstPlanId}", Json(secondPayload));
		Assert.Equal(HttpStatusCode.Conflict, mutateSupersededResp.StatusCode);
	}

	[Fact]
	public async Task WorkoutPlans_EnforcesRbacAndAntiIdorForMembers()
	{
		var (memberA, professional, exerciseA, _) = await SeedEligibleMemberProfessionalAndExercisesAsync();
		var otherMember = new Member(Guid.CreateVersion7(), "Outro Aluno", $"OTH-{Guid.NewGuid():N}"[..14], new DateOnly(1996, 8, 20));
		otherMember.SignParQ(DateTime.UtcNow);

		using (var scope = factory.Services.CreateScope())
		{
			var db = scope.ServiceProvider.GetRequiredService<AcademyDbContext>();
			db.Members.Add(otherMember);
			await db.SaveChangesAsync();
		}

		var startDate = DateOnly.FromDateTime(DateTime.UtcNow);
		using var professionalClient = CreateClientForRole("Professional", professional.UserId);
		var payload = JsonSerializer.Serialize(new
		{
			memberId = memberA.Id,
			professionalId = professional.Id,
			goal = "Força Base",
			startDate = startDate.ToString("yyyy-MM-dd"),
			expirationDate = startDate.AddDays(30).ToString("yyyy-MM-dd"),
			items = new[] { new { exerciseId = exerciseA.Id, split = "A", order = 1, sets = 4, repetitions = 8, weight = (decimal?)60m, restSeconds = 90 } }
		});

		using var createResp = await professionalClient.PostAsync("/api/v1/workout-plans", Json(payload));
		Assert.Equal(HttpStatusCode.Created, createResp.StatusCode);

		using var memberAClient = CreateClientForRole("Member", memberA.UserId);
		using var forbiddenCreate = await memberAClient.PostAsync("/api/v1/workout-plans", Json(payload));
		Assert.Equal(HttpStatusCode.Forbidden, forbiddenCreate.StatusCode);

		using var otherMemberClient = CreateClientForRole("Member", otherMember.UserId);

		using var idorActive = await otherMemberClient.GetAsync($"/api/v1/workout-plans/member/{memberA.Id}/active");
		Assert.Equal(HttpStatusCode.Forbidden, idorActive.StatusCode);
		using var idorHistory = await otherMemberClient.GetAsync($"/api/v1/workout-plans/member/{memberA.Id}/history");
		Assert.Equal(HttpStatusCode.Forbidden, idorHistory.StatusCode);
	}
	[Fact]
	public async Task CreateWorkoutPlan_WithoutParQOrWithExpiredLicense_ReturnsUnprocessableEntity()
	{
		var (_, professional, exerciseA, _) = await SeedEligibleMemberProfessionalAndExercisesAsync();
		var startDate = DateOnly.FromDateTime(DateTime.UtcNow);
		var unsignedMember = new Member(Guid.CreateVersion7(), "Sem ParQ", $"NPQ-{Guid.NewGuid():N}"[..14], new DateOnly(1992, 5, 5));
		var plan = new Plan($"Plano ParQ {Guid.NewGuid():N}", 150m, 0m, 3, 5);
		var enrollment = new Enrollment(unsignedMember.Id, plan.Id, startDate, startDate.AddMonths(3), 150m);
		var expiredProfessional = new Professional(
		Guid.CreateVersion7(),
		"Prof Vencido",
		$"EXP-{Guid.NewGuid():N}"[..14],
		$"CREF-{Guid.NewGuid():N}"[..12],
		startDate.AddDays(-1),
		"Musculação");
		using (var scope = factory.Services.CreateScope())
		{
			var db = scope.ServiceProvider.GetRequiredService<AcademyDbContext>();
			db.Members.Add(unsignedMember);
			db.Plans.Add(plan);
			db.Enrollments.Add(enrollment);
			db.Professionals.Add(expiredProfessional);
			await db.SaveChangesAsync();
		}
		using var adminClient = CreateClientForRole("Admin");
		var noParQPayload = JsonSerializer.Serialize(new
		{
			memberId = unsignedMember.Id,
			professionalId = professional.Id,
			goal = "Treino Bloqueado ParQ",
			startDate = startDate.ToString("yyyy-MM-dd"),
			expirationDate = startDate.AddDays(30).ToString("yyyy-MM-dd"),
			items = new[] { new { exerciseId = exerciseA.Id, split = "A", order = 1, sets = 3, repetitions = 10, weight = (decimal?)20m, restSeconds = 60 } }
		});
		using var noParQResp = await adminClient.PostAsync("/api/v1/workout-plans", Json(noParQPayload));
		Assert.Equal(HttpStatusCode.UnprocessableEntity, noParQResp.StatusCode);
		var (eligibleMember, _, _, _) = await SeedEligibleMemberProfessionalAndExercisesAsync();
		var expiredProfPayload = JsonSerializer.Serialize(new
		{
			memberId = eligibleMember.Id,
			professionalId = expiredProfessional.Id,
			goal = "Treino Bloqueado Licença",
			startDate = startDate.ToString("yyyy-MM-dd"),
			expirationDate = startDate.AddDays(30).ToString("yyyy-MM-dd"),
			items = new[] { new { exerciseId = exerciseA.Id, split = "A", order = 1, sets = 3, repetitions = 10, weight = (decimal?)20m, restSeconds = 60 } }
		});
		using var expiredProfResp = await adminClient.PostAsync("/api/v1/workout-plans", Json(expiredProfPayload));
		Assert.Equal(HttpStatusCode.UnprocessableEntity, expiredProfResp.StatusCode);
	}
	[Fact]
	public async Task CreateWorkoutPlan_WhenProfessionalSpoofsAnotherProfessionalId_ReturnsForbidden()
	{
		var (member, professionalA, exerciseA, _) = await SeedEligibleMemberProfessionalAndExercisesAsync();
		var professionalB = new Professional(
		Guid.CreateVersion7(),
		"Outro Treinador",
		$"PRB-{Guid.NewGuid():N}"[..14],
		$"CREF-{Guid.NewGuid():N}"[..12],
		DateOnly.FromDateTime(DateTime.UtcNow.AddYears(2)),
		"Funcional");
		using (var scope = factory.Services.CreateScope())
		{
			var db = scope.ServiceProvider.GetRequiredService<AcademyDbContext>();
			db.Professionals.Add(professionalB);
			await db.SaveChangesAsync();
		}
		var startDate = DateOnly.FromDateTime(DateTime.UtcNow);
		using var clientProfA = CreateClientForRole("Professional", professionalA.UserId);
		var spoofPayload = JsonSerializer.Serialize(new
		{
			memberId = member.Id,
			professionalId = professionalB.Id,
			goal = "Tentativa Falsificação Autoria",
			startDate = startDate.ToString("yyyy-MM-dd"),
			expirationDate = startDate.AddDays(30).ToString("yyyy-MM-dd"),
			items = new[] { new { exerciseId = exerciseA.Id, split = "A", order = 1, sets = 3, repetitions = 10, weight = (decimal?)20m, restSeconds = 60 } }
		});
		using var response = await clientProfA.PostAsync("/api/v1/workout-plans", Json(spoofPayload));
		Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
	}
	[Fact]
	public async Task UpdateWorkoutPlan_WhenProfessionalLicenseIsExpired_ReturnsUnprocessableEntity()
	{
		var (_, _, exerciseA, exerciseB) = await SeedEligibleMemberProfessionalAndExercisesAsync();
		var today = DateOnly.FromDateTime(DateTime.UtcNow);
		var member = new Member(Guid.CreateVersion7(), "Aluno Update Expirado", $"UPE-{Guid.NewGuid():N}"[..14], new DateOnly(1993, 7, 12));
		member.SignParQ(DateTime.UtcNow);
		var expiringProfessional = new Professional(
		Guid.CreateVersion7(),
		"Prof Licença Curta",
		$"PLC-{Guid.NewGuid():N}"[..14],
		$"CREF-{Guid.NewGuid():N}"[..12],
		today.AddDays(-1),
		"Musculação");
		var existingPlan = WorkoutPlan.Create(
		member.Id,
		expiringProfessional.Id,
		"Ficha Existente",
		today.AddDays(-10),
		today.AddDays(20),
		[new WorkoutItemInput(exerciseA.Id, "A", 1, 3, 12, 25m, 60)],
		utcNow: DateTime.UtcNow.AddDays(-10));
		using (var scope = factory.Services.CreateScope())
		{
			var db = scope.ServiceProvider.GetRequiredService<AcademyDbContext>();
			db.Members.Add(member);
			db.Professionals.Add(expiringProfessional);
			db.WorkoutPlans.Add(existingPlan);
			await db.SaveChangesAsync();
		}
		using var professionalClient = CreateClientForRole("Professional", expiringProfessional.UserId);
		var updatePayload = JsonSerializer.Serialize(new
		{
			goal = "Tentativa de Edição com Licença Vencida",
			notes = "Bloqueado",
			startDate = today.AddDays(-10).ToString("yyyy-MM-dd"),
			expirationDate = today.AddDays(25).ToString("yyyy-MM-dd"),
			items = new[] { new { exerciseId = exerciseB.Id, split = "A", order = 1, sets = 4, repetitions = 10, weight = (decimal?)35m, restSeconds = 60 } }
		});
		using var response = await professionalClient.PutAsync($"/api/v1/workout-plans/{existingPlan.Id}", Json(updatePayload));
		Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
	}
	[Fact]
	public async Task CreateWorkoutPlan_WithInvalidFieldRanges_ReturnsBadRequestBeforeDomain()
	{
		var (member, professional, exerciseA, _) = await SeedEligibleMemberProfessionalAndExercisesAsync();
		var startDate = DateOnly.FromDateTime(DateTime.UtcNow);
		using var professionalClient = CreateClientForRole("Professional", professional.UserId);
		var invalidPayload = JsonSerializer.Serialize(new
		{
			memberId = member.Id,
			professionalId = professional.Id,
			goal = "",
			startDate = startDate.ToString("yyyy-MM-dd"),
			expirationDate = startDate.AddDays(30).ToString("yyyy-MM-dd"),
			items = new[] { new { exerciseId = exerciseA.Id, split = "A", order = 1, sets = 0, repetitions = 10, weight = (decimal?)20m, restSeconds = 60 } }
		});
		using var response = await professionalClient.PostAsync("/api/v1/workout-plans", Json(invalidPayload));
		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
	}
	[Fact]
	public async Task CreateWorkoutPlan_WhenProfessionalIsInactive_ReturnsUnprocessableEntity()
	{
		var (member, _, exerciseA, _) = await SeedEligibleMemberProfessionalAndExercisesAsync();
		var startDate = DateOnly.FromDateTime(DateTime.UtcNow);

		var inactiveProfessional = new Professional(
			Guid.CreateVersion7(),
			"Prof Inativo API",
			$"INA-{Guid.NewGuid():N}"[..14],
			$"CREF-{Guid.NewGuid():N}"[..12],
			startDate.AddYears(1),
			"Musculação");
		inactiveProfessional.Update("Prof Inativo API", startDate.AddYears(1), EProfessionalStatus.Inactive, "Musculação");

		using (var scope = factory.Services.CreateScope())
		{
			var db = scope.ServiceProvider.GetRequiredService<AcademyDbContext>();
			db.Professionals.Add(inactiveProfessional);
			await db.SaveChangesAsync();
		}

		using var adminClient = CreateClientForRole("Admin");
		var payload = JsonSerializer.Serialize(new
		{
			memberId = member.Id,
			professionalId = inactiveProfessional.Id,
			goal = "Treino com Profissional Inativo",
			startDate = startDate.ToString("yyyy-MM-dd"),
			expirationDate = startDate.AddDays(30).ToString("yyyy-MM-dd"),
			items = new[] { new { exerciseId = exerciseA.Id, split = "A", order = 1, sets = 3, repetitions = 10, weight = (decimal?)20m, restSeconds = 60 } }
		});

		using var response = await adminClient.PostAsync("/api/v1/workout-plans", Json(payload));
		Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
	}

	[Fact]
	public async Task CreateWorkoutPlan_WhenExerciseIsInactive_ReturnsUnprocessableEntity()
	{
		var (member, professional, _, _) = await SeedEligibleMemberProfessionalAndExercisesAsync();
		var inactiveExercise = new Exercise($"Exercício Desativado {Guid.NewGuid():N}", EMuscleGroup.Back, "Máquina", EDifficultyLevel.Beginner);
		inactiveExercise.Deactivate();

		using (var scope = factory.Services.CreateScope())
		{
			var db = scope.ServiceProvider.GetRequiredService<AcademyDbContext>();
			db.Exercises.Add(inactiveExercise);
			await db.SaveChangesAsync();
		}

		var startDate = DateOnly.FromDateTime(DateTime.UtcNow);
		using var professionalClient = CreateClientForRole("Professional", professional.UserId);
		var payload = JsonSerializer.Serialize(new
		{
			memberId = member.Id,
			professionalId = professional.Id,
			goal = "Treino com Exercício Inativo",
			startDate = startDate.ToString("yyyy-MM-dd"),
			expirationDate = startDate.AddDays(30).ToString("yyyy-MM-dd"),
			items = new[] { new { exerciseId = inactiveExercise.Id, split = "A", order = 1, sets = 3, repetitions = 10, weight = (decimal?)20m, restSeconds = 60 } }
		});

		using var response = await professionalClient.PostAsync("/api/v1/workout-plans", Json(payload));
		Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
	}

	[Fact]
	public async Task UpdateWorkoutPlan_ActivePlanWithValidData_UpdatesPlanAndItems()
	{
		var (member, professional, exerciseA, exerciseB) = await SeedEligibleMemberProfessionalAndExercisesAsync();
		var startDate = DateOnly.FromDateTime(DateTime.UtcNow);
		using var professionalClient = CreateClientForRole("Professional", professional.UserId);

		var createPayload = JsonSerializer.Serialize(new
		{
			memberId = member.Id,
			professionalId = professional.Id,
			goal = "Treino Inicial",
			notes = "Observação inicial",
			startDate = startDate.ToString("yyyy-MM-dd"),
			expirationDate = startDate.AddDays(30).ToString("yyyy-MM-dd"),
			items = new[] { new { exerciseId = exerciseA.Id, split = "A", order = 1, sets = 3, repetitions = 12, weight = (decimal?)25m, restSeconds = 60 } }
		});

		using var createResp = await professionalClient.PostAsync("/api/v1/workout-plans", Json(createPayload));
		Assert.Equal(HttpStatusCode.Created, createResp.StatusCode);
		using var createdDoc = JsonDocument.Parse(await createResp.Content.ReadAsStringAsync());
		var planId = createdDoc.RootElement.GetProperty("id").GetGuid();

		var updatePayload = JsonSerializer.Serialize(new
		{
			goal = "Treino Atualizado",
			notes = "Carga aumentada",
			startDate = startDate.ToString("yyyy-MM-dd"),
			expirationDate = startDate.AddDays(45).ToString("yyyy-MM-dd"),
			items = new[]
			{
				new { exerciseId = exerciseB.Id, split = "B", order = 1, sets = 4, repetitions = 10, weight = (decimal?)55m, restSeconds = 90, notes = "Foco excêntrico" }
			}
		});

		using var updateResp = await professionalClient.PutAsync($"/api/v1/workout-plans/{planId}", Json(updatePayload));
		Assert.Equal(HttpStatusCode.OK, updateResp.StatusCode);

		using var updatedDoc = JsonDocument.Parse(await updateResp.Content.ReadAsStringAsync());
		var root = updatedDoc.RootElement;
		Assert.Equal("Treino Atualizado", root.GetProperty("goal").GetString());
		Assert.Equal("Carga aumentada", root.GetProperty("notes").GetString());
		Assert.Equal(1, root.GetProperty("version").GetInt32());

		var items = root.GetProperty("items").EnumerateArray().ToList();
		Assert.Single(items);
		Assert.Equal(exerciseB.Id, items[0].GetProperty("exerciseId").GetGuid());
		Assert.Equal("B", items[0].GetProperty("split").GetString());
		Assert.Equal(55m, items[0].GetProperty("weight").GetDecimal());
	}

	private async Task<(Member Member, Professional Professional, Exercise ExerciseA, Exercise ExerciseB)> SeedEligibleMemberProfessionalAndExercisesAsync(
	bool freezeEnrollment = false)
	{
		var member = new Member(Guid.CreateVersion7(), "Aluno Treino", $"TRN-{Guid.NewGuid():N}"[..14], new DateOnly(1993, 7, 12));
		member.SignParQ(DateTime.UtcNow);
		var professional = new Professional(
		Guid.CreateVersion7(),
		"Treinador Silva",
		$"PRO-{Guid.NewGuid():N}"[..14],
		$"CREF-{Guid.NewGuid():N}"[..12],
		DateOnly.FromDateTime(DateTime.UtcNow.AddYears(2)),
		"Musculação");
		var plan = new Plan($"Plano Treino {Guid.NewGuid():N}", 150m, 0m, 3, 5);
		var exerciseA = new Exercise($"Supino Reto {Guid.NewGuid():N}", EMuscleGroup.Chest, "Barra", EDifficultyLevel.Intermediate);
		var exerciseB = new Exercise($"Agachamento Livre {Guid.NewGuid():N}", EMuscleGroup.Legs, "Rack", EDifficultyLevel.Intermediate);
		var startDate = DateOnly.FromDateTime(DateTime.UtcNow);
		var enrollment = new Enrollment(member.Id, plan.Id, startDate, startDate.AddMonths(3), 150m);
		if (freezeEnrollment)
			enrollment.Freeze(startDate);
		using var scope = factory.Services.CreateScope();
		var db = scope.ServiceProvider.GetRequiredService<AcademyDbContext>();
		db.Members.Add(member);
		db.Professionals.Add(professional);
		db.Plans.Add(plan);
		db.Exercises.AddRange(exerciseA, exerciseB);
		db.Enrollments.Add(enrollment);
		await db.SaveChangesAsync();
		return (member, professional, exerciseA, exerciseB);
	}
	private HttpClient CreateClientForRole(string role, Guid? userId = null)
	{
		var client = factory.CreateClient();
		client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", CreateToken(role, userId));
		return client;
	}
	private static StringContent Json(string value) => new(value, Encoding.UTF8, "application/json");
	private static string CreateToken(string role, Guid? userId = null)
	{
		var claims = new[]
		{
			new Claim(JwtRegisteredClaimNames.Sub, (userId ?? Guid.NewGuid()).ToString()),
			new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
			new Claim("role", role)
		};
		var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes("test-signing-key-with-at-least-32-characters"));

		var token = new JwtSecurityToken(
		issuer: "TraininApp.API",
		audience: "TraininApp.Client",
		claims: claims,
		expires: DateTime.UtcNow.AddMinutes(5),
		signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256));
		return new JwtSecurityTokenHandler().WriteToken(token);
	}

	[Fact]
	public async Task ProfessionalWithoutProfessionalProfile_Returns403Forbidden()
	{
		var (member, existingProfessional, exerciseA, _) = await SeedEligibleMemberProfessionalAndExercisesAsync();
		var startDate = DateOnly.FromDateTime(DateTime.UtcNow);

		// Usuário autenticado com role Professional, mas sem registro vinculado na tabela Professionals
		var orphanProfessionalUserId = Guid.CreateVersion7();
		using var orphanProfessionalClient = CreateClientForRole("Professional", orphanProfessionalUserId);

		// Cenário 1: envia um ProfessionalId válido existente no payload (não deve fazer fallback)
		var payloadWithExistingProfessionalId = JsonSerializer.Serialize(new
		{
			memberId = member.Id,
			professionalId = existingProfessional.Id,
			goal = "Tentativa Fallback Profissional Existente",
			startDate = startDate.ToString("yyyy-MM-dd"),
			expirationDate = startDate.AddDays(30).ToString("yyyy-MM-dd"),
			items = new[] { new { exerciseId = exerciseA.Id, split = "A", order = 1, sets = 3, repetitions = 10, weight = (decimal?)20m, restSeconds = 60 } }
		});

		using var responseWithId = await orphanProfessionalClient.PostAsync("/api/v1/workout-plans", Json(payloadWithExistingProfessionalId));
		Assert.Equal(HttpStatusCode.Forbidden, responseWithId.StatusCode);

		// Cenário 2: envia ProfessionalId vazio (não deve gerar 500)
		var payloadWithEmptyProfessionalId = JsonSerializer.Serialize(new
		{
			memberId = member.Id,
			professionalId = Guid.Empty,
			goal = "Tentativa Sem ProfessionalId",
			startDate = startDate.ToString("yyyy-MM-dd"),
			expirationDate = startDate.AddDays(30).ToString("yyyy-MM-dd"),
			items = new[] { new { exerciseId = exerciseA.Id, split = "A", order = 1, sets = 3, repetitions = 10, weight = (decimal?)20m, restSeconds = 60 } }
		});

		using var responseEmptyId = await orphanProfessionalClient.PostAsync("/api/v1/workout-plans", Json(payloadWithEmptyProfessionalId));
		Assert.Equal(HttpStatusCode.Forbidden, responseEmptyId.StatusCode);
	}
}