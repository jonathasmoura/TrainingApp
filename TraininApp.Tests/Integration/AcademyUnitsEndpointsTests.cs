using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.Tokens;
using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using TraininApp.API.Contracts.AcademyUnits;
using TraininApp.API.Contracts.Common;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;
using TraininApp.Application.Interfaces;
using TraininApp.Domain.Entities;
using TraininApp.Domain.Enums;
using TraininApp.Infrastructure.Authentication;
using TraininApp.Infrastructure.Persistence;
using Xunit;

namespace TraininApp.Tests.Integration;

public sealed class AcademyUnitsEndpointsTests : IAsyncLifetime
{
	private readonly string _connectionString;
	private readonly SqliteConnection _keeperConnection;
	private readonly UnitCheckInsIntegrationTests.RelationalCheckInWebApplicationFactory _factory;

	public AcademyUnitsEndpointsTests()
	{
		_connectionString = $"Data Source=file:academyunits_{Guid.NewGuid():N}?mode=memory&cache=shared";
		_keeperConnection = new SqliteConnection(_connectionString);
		_keeperConnection.Open();
		_factory = new UnitCheckInsIntegrationTests.RelationalCheckInWebApplicationFactory(_connectionString);
	}

	public async Task InitializeAsync()
	{
		using var scope = _factory.Services.CreateScope();
		var db = scope.ServiceProvider.GetRequiredService<AcademyDbContext>();
		await db.Database.EnsureCreatedAsync();
	}

	public async Task DisposeAsync()
	{
		await _factory.DisposeAsync();
		await _keeperConnection.DisposeAsync();
	}

	[Fact]
	public async Task ListAndGetById_AsMember_ReturnsActiveOnlyAndHidesInactiveWith404()
	{
		Guid inactiveUnitId;
		await using (var scope = _factory.Services.CreateAsyncScope())
		{
			var db = scope.ServiceProvider.GetRequiredService<AcademyDbContext>();
			var inactiveUnit = new AcademyUnit("INA-01", "Unidade Inativa", "44555666000177", "America/Sao_Paulo");
			inactiveUnit.Deactivate(DateTime.UtcNow);
			db.AcademyUnits.Add(inactiveUnit);
			await db.SaveChangesAsync();
			inactiveUnitId = inactiveUnit.Id;
		}

		using var memberClient = CreateClientForRole(AppRoles.Member);

		var listResponse = await memberClient.GetAsync("/api/v1/academy-units?active=false");
		Assert.Equal(HttpStatusCode.OK, listResponse.StatusCode);
		var listPayload = await listResponse.Content.ReadFromJsonAsync<PagedResponse<AcademyUnitResponse>>();
		Assert.NotNull(listPayload);
		Assert.DoesNotContain(listPayload.Items, u => u.Id == inactiveUnitId);
		Assert.Contains(listPayload.Items, u => u.Id == AcademyUnit.DefaultHeadquartersId);

		var getInactiveResponse = await memberClient.GetAsync($"/api/v1/academy-units/{inactiveUnitId}");
		Assert.Equal(HttpStatusCode.NotFound, getInactiveResponse.StatusCode);
	}

	[Fact]
	public async Task CreateUnit_AsProfessional_ReturnsForbidden()
	{
		using var client = CreateClientForRole(AppRoles.Professional);

		var response = await client.PostAsJsonAsync("/api/v1/academy-units", new CreateAcademyUnitRequest(
			"SP-99",
			"Unidade Teste",
			"11222333000181",
			"America/Sao_Paulo"));

		Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
	}

	[Fact]
	public async Task FullLifecycleIdempotencyAndReuseAfterDeactivation_AsAdmin_WorksEndToEndWithTimelineAudit()
	{
		using var adminClient = CreateClientForRole(AppRoles.Admin);

		var createResponse = await adminClient.PostAsJsonAsync("/api/v1/academy-units", new CreateAcademyUnitRequest(
			"poa-01",
			"Unidade Moinhos",
			"33.444.555/0001-09",
			"America/Sao_Paulo"));

		Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);
		var created = await createResponse.Content.ReadFromJsonAsync<AcademyUnitResponse>();
		Assert.NotNull(created);
		Assert.Equal("POA-01", created.Code);
		Assert.Equal("33444555000109", created.TaxId);
		Assert.True(created.Active);

		var updateResponse = await adminClient.PutAsJsonAsync($"/api/v1/academy-units/{created.Id}", new UpdateAcademyUnitRequest(
			"poa-02",
			"Unidade Moinhos Atualizada",
			"33444555000109",
			"America/Fortaleza"));

		Assert.Equal(HttpStatusCode.OK, updateResponse.StatusCode);
		var updated = await updateResponse.Content.ReadFromJsonAsync<AcademyUnitResponse>();
		Assert.NotNull(updated);
		Assert.Equal("POA-02", updated.Code);
		Assert.Equal("America/Fortaleza", updated.TimeZoneId);

		var deactivateResponse1 = await adminClient.PatchAsync($"/api/v1/academy-units/{created.Id}/deactivate", null);
		var deactivateResponse2 = await adminClient.PatchAsync($"/api/v1/academy-units/{created.Id}/deactivate", null);
		Assert.Equal(HttpStatusCode.NoContent, deactivateResponse1.StatusCode);
		Assert.Equal(HttpStatusCode.NoContent, deactivateResponse2.StatusCode);

		var adminGetInactive = await adminClient.GetAsync($"/api/v1/academy-units/{created.Id}");
		Assert.Equal(HttpStatusCode.OK, adminGetInactive.StatusCode);

		var recreateResponse = await adminClient.PostAsJsonAsync("/api/v1/academy-units", new CreateAcademyUnitRequest(
			"POA-02",
			"Nova Unidade Moinhos",
			"33444555000109",
			"America/Sao_Paulo"));

		Assert.Equal(HttpStatusCode.Created, recreateResponse.StatusCode);

		var reactivateConflictResponse = await adminClient.PatchAsync($"/api/v1/academy-units/{created.Id}/activate", null);
		Assert.Equal(HttpStatusCode.Conflict, reactivateConflictResponse.StatusCode);

		await using var scope = _factory.Services.CreateAsyncScope();
		var db = scope.ServiceProvider.GetRequiredService<AcademyDbContext>();
		var auditEvents = await db.TimelineEntries
			.Where(t => t.RelatedEntityId == created.Id && t.RelatedEntityType == "AcademyUnit")
			.Select(t => t.EventType)
			.ToListAsync();

		Assert.Single(auditEvents, e => e == "AcademyUnitCreated");
		Assert.Single(auditEvents, e => e == "AcademyUnitUpdated");
		Assert.Single(auditEvents, e => e == "AcademyUnitDeactivated");
	}
	[Fact]
	public async Task DeactivateUnit_WithActiveMemberOrFrozenEnrollment_ReturnsConflict()
	{
		Guid unitWithMemberId;
		Guid unitWithFrozenEnrollmentId;

		await using (var scope = _factory.Services.CreateAsyncScope())
		{
			var db = scope.ServiceProvider.GetRequiredService<AcademyDbContext>();

			var unit1 = new AcademyUnit("U-MEM", "Unidade Com Membro", "61111222000133", "America/Sao_Paulo");
			var unit2 = new AcademyUnit("U-ENR", "Unidade Com Matrícula", "62222333000144", "America/Sao_Paulo");
			db.AcademyUnits.AddRange(unit1, unit2);

			var user1 = new ApplicationUser { UserName = "mem.unit1", Email = "mem.unit1@test.local", FirstName = "Ana", LastName = "Silva" };
			var user2 = new ApplicationUser { UserName = "mem.unit2", Email = "mem.unit2@test.local", FirstName = "Bruno", LastName = "Costa" };
			db.Users.AddRange(user1, user2);

			var member1 = new Member(user1.Id, "Ana Silva", "71111222333", new DateOnly(1995, 5, 10), homeUnitId: unit1.Id);
			var member2 = new Member(user2.Id, "Bruno Costa", "72222333444", new DateOnly(1992, 8, 20), homeUnitId: AcademyUnit.DefaultHeadquartersId);
			db.Members.AddRange(member1, member2);

			var plan = await db.Plans.FirstAsync();
			var enrollment = new Enrollment(
				member2.Id,
				plan.Id,
				unit2.Id,
				new DateOnly(2026, 12, 1),
				new DateOnly(2027, 1, 1),
				310m);
			enrollment.Freeze(new DateOnly(2026, 12, 10));
			db.Enrollments.Add(enrollment);

			await db.SaveChangesAsync();
			unitWithMemberId = unit1.Id;
			unitWithFrozenEnrollmentId = unit2.Id;
		}

		using var adminClient = CreateClientForRole(AppRoles.Admin);

		var resp1 = await adminClient.PatchAsync($"/api/v1/academy-units/{unitWithMemberId}/deactivate", null);
		Assert.Equal(HttpStatusCode.Conflict, resp1.StatusCode);
		var problem1 = await resp1.Content.ReadFromJsonAsync<ProblemDetails>();
		Assert.Equal("AcademyUnit.HasActiveDependencies", problem1?.Title);

		var resp2 = await adminClient.PatchAsync($"/api/v1/academy-units/{unitWithFrozenEnrollmentId}/deactivate", null);
		Assert.Equal(HttpStatusCode.Conflict, resp2.StatusCode);
		var problem2 = await resp2.Content.ReadFromJsonAsync<ProblemDetails>();
		Assert.Equal("AcademyUnit.HasActiveDependencies", problem2?.Title);
	}

	[Fact]
	public async Task ConcurrentCreateSameCode_OnlyOneSucceedsAndOtherGetsConflict()
	{
		using var adminClient1 = CreateClientForRole(AppRoles.Admin);
		using var adminClient2 = CreateClientForRole(AppRoles.Admin);

		var task1 = adminClient1.PostAsJsonAsync("/api/v1/academy-units", new CreateAcademyUnitRequest(
			"RACE-01",
			"Unidade Corrida A",
			"81111222000155",
			"America/Sao_Paulo"));

		var task2 = adminClient2.PostAsJsonAsync("/api/v1/academy-units", new CreateAcademyUnitRequest(
			"race-01",
			"Unidade Corrida B",
			"82222333000166",
			"America/Sao_Paulo"));

		var responses = await Task.WhenAll(task1, task2);
		var statusCodes = responses.Select(r => r.StatusCode).OrderBy(s => s).ToArray();

		Assert.Equal([HttpStatusCode.Created, HttpStatusCode.Conflict], statusCodes);
	}

	[Fact]
	public async Task ValidationAndNotFound_ReturnsExpectedProblemDetails()
	{
		using var adminClient = CreateClientForRole(AppRoles.Admin);

		var invalidTzResponse = await adminClient.PostAsJsonAsync("/api/v1/academy-units", new CreateAcademyUnitRequest(
			"TZ-ERR",
			"Unidade Fuso Inválido",
			"91111222000177",
			"Invalid/Zone"));

		Assert.Equal(HttpStatusCode.BadRequest, invalidTzResponse.StatusCode);

		var notFoundResponse = await adminClient.GetAsync($"/api/v1/academy-units/{Guid.NewGuid()}");
		Assert.Equal(HttpStatusCode.NotFound, notFoundResponse.StatusCode);

		var hqDeactivateResponse = await adminClient.PatchAsync($"/api/v1/academy-units/{AcademyUnit.DefaultHeadquartersId}/deactivate", null);
		Assert.Equal(HttpStatusCode.Conflict, hqDeactivateResponse.StatusCode);
	}

	[Fact]
	public async Task CreateUnit_WhenTimelinePersistenceFails_RollsBackUnitAtomically()
	{
		using var failingFactory = _factory.WithWebHostBuilder(builder =>
		{
			builder.ConfigureServices(services =>
			{
				services.RemoveAll<ITimelineService>();
				services.AddScoped<ITimelineService, FailingAcademyUnitTimelineService>();
			});
		});

		using var adminClient = failingFactory.CreateClient();
		adminClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", CreateToken(AppRoles.Admin));

		var response = await adminClient.PostAsJsonAsync("/api/v1/academy-units", new CreateAcademyUnitRequest(
			"ROLL-01",
			"Unidade Rollback",
			"95111222000188",
			"America/Sao_Paulo"));

		Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);

		await using var scope = _factory.Services.CreateAsyncScope();
		var db = scope.ServiceProvider.GetRequiredService<AcademyDbContext>();
		Assert.False(await db.AcademyUnits.AnyAsync(u => u.Code == "ROLL-01"));
	}

	private HttpClient CreateClientForRole(string role)
	{
		var client = _factory.CreateClient();
		client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", CreateToken(role));
		return client;
	}

	private static string CreateToken(string role)
	{
		var claims = new[]
		{
			new Claim(JwtRegisteredClaimNames.Sub, Guid.NewGuid().ToString()),
			new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
			new Claim("role", role)
		};
		var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes("test-signing-key-with-at-least-32-characters"));
		var token = new JwtSecurityToken("TraininApp.API", "TraininApp.Client", claims, expires: DateTime.UtcNow.AddMinutes(5), signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256));
		return new JwtSecurityTokenHandler().WriteToken(token);
	}

	private sealed class FailingAcademyUnitTimelineService : ITimelineService
	{
		public Task AddMemberCreatedAsync(Guid memberId, CancellationToken cancellationToken) => Task.CompletedTask;
		public Task AddProfessionalCreatedAsync(Guid professionalId, CancellationToken cancellationToken) => Task.CompletedTask;
		public Task AddEnrollmentCreatedAsync(Guid memberId, Guid enrollmentId, CancellationToken cancellationToken) => Task.CompletedTask;
		public Task AddEnrollmentUpdatedAsync(Guid memberId, Guid enrollmentId, CancellationToken cancellationToken) => Task.CompletedTask;
		public Task AddEnrollmentCancelledAsync(Guid memberId, Guid enrollmentId, CancellationToken cancellationToken) => Task.CompletedTask;
		public Task AddWorkoutPlanCreatedAsync(Guid memberId, Guid professionalId, Guid workoutPlanId, CancellationToken cancellationToken) => Task.CompletedTask;
		public Task AddWorkoutPlanUpdatedAsync(Guid memberId, Guid professionalId, Guid workoutPlanId, CancellationToken cancellationToken) => Task.CompletedTask;
		public Task AddInstallmentPaidAsync(Guid memberId, Guid installmentId, CancellationToken cancellationToken) => Task.CompletedTask;
		public Task AddUnitCheckInRegisteredAsync(Guid memberId, Guid unitId, Guid checkInId, CancellationToken cancellationToken) => Task.CompletedTask;
		public Task AddEnrollmentClosedAsync(Guid memberId, Guid enrollmentId, CancellationToken cancellationToken) => Task.CompletedTask;
		public Task AddParQRenewedAsync(Guid memberId, Guid memberUserId, Guid? performedByUserId, CancellationToken cancellationToken) => Task.CompletedTask;
		public Task<PagedResult<TimelineEntryDto>> GetMemberTimelineAsync(Guid memberId, DateTime? fromUtc, DateTime? toUtc, string? eventType, int page, int pageSize, CancellationToken cancellationToken) => throw new NotSupportedException();
		public Task<PagedResult<TimelineEntryDto>> GetProfessionalTimelineAsync(Guid professionalId, DateTime? fromUtc, DateTime? toUtc, string? eventType, int page, int pageSize, CancellationToken cancellationToken) => throw new NotSupportedException();

		public Task AddAcademyUnitCreatedAsync(Guid unitId, Guid? performedByUserId, CancellationToken cancellationToken)
			=> throw new InvalidOperationException("Simulated timeline failure.");

		public Task AddAcademyUnitUpdatedAsync(Guid unitId, Guid? performedByUserId, CancellationToken cancellationToken) => Task.CompletedTask;
		public Task AddAcademyUnitActivatedAsync(Guid unitId, Guid? performedByUserId, CancellationToken cancellationToken) => Task.CompletedTask;
		public Task AddAcademyUnitDeactivatedAsync(Guid unitId, Guid? performedByUserId, CancellationToken cancellationToken) => Task.CompletedTask;
		public Task AddMemberHomeUnitTransferredAsync(Guid memberId, Guid fromUnitId, Guid toUnitId, Guid? performedByUserId, CancellationToken cancellationToken) => Task.CompletedTask;
	}
}