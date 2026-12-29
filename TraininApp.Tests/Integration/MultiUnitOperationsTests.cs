using Microsoft.AspNetCore.Hosting;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using TraininApp.API.Contracts.Common;
using TraininApp.API.Contracts.Enrollments;
using TraininApp.API.Contracts.Members;
using TraininApp.Application.Features.Installments;
using TraininApp.Domain.Entities;
using TraininApp.Domain.Enums;
using TraininApp.Infrastructure.Authentication;
using TraininApp.Infrastructure.Persistence;
using TraininApp.Infrastructure.Repositories;
using TraininApp.Infrastructure.Services;
using Xunit;

namespace TraininApp.Tests.Integration;

public sealed class MultiUnitOperationsTests : IAsyncLifetime
{
	private readonly string _connectionString;
	private readonly SqliteConnection _keeperConnection;
	private readonly UnitCheckInsIntegrationTests.RelationalCheckInWebApplicationFactory _factory;

	public MultiUnitOperationsTests()
	{
		_connectionString = $"Data Source=file:multiunitops_{Guid.NewGuid():N}?mode=memory&cache=shared";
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
	public async Task ListMembers_WithHomeUnitIdFilter_ReturnsOnlyMembersFromRequestedUnit()
	{
		Guid branchUnitId;
		Guid hqMemberId;
		Guid branchMemberId;

		await using (var scope = _factory.Services.CreateAsyncScope())
		{
			var db = scope.ServiceProvider.GetRequiredService<AcademyDbContext>();
			var branchUnit = new AcademyUnit("UNIT-BR", "Filial Norte", "11222333000181");
			db.AcademyUnits.Add(branchUnit);

			var user1 = Guid.CreateVersion7();
			var user2 = Guid.CreateVersion7();
			db.Users.AddRange(CreateUser(user1), CreateUser(user2));

			var hqMember = new Member(user1, "Aluno Matriz", "12345678901", new DateOnly(1994, 1, 10), homeUnitId: AcademyUnit.DefaultHeadquartersId);
			var branchMember = new Member(user2, "Aluno Filial", "98765432100", new DateOnly(1995, 2, 20), homeUnitId: branchUnit.Id);
			db.Members.AddRange(hqMember, branchMember);

			await db.SaveChangesAsync();
			branchUnitId = branchUnit.Id;
			hqMemberId = hqMember.Id;
			branchMemberId = branchMember.Id;
		}

		using var adminClient = CreateClientForRole(AppRoles.Admin);
		var response = await adminClient.GetAsync($"/api/v1/members?homeUnitId={branchUnitId}");

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		var payload = await response.Content.ReadFromJsonAsync<PagedResponse<MemberResponse>>();
		Assert.NotNull(payload);
		Assert.Contains(payload.Items, m => m.Id == branchMemberId && m.HomeUnitId == branchUnitId);
		Assert.DoesNotContain(payload.Items, m => m.Id == hqMemberId);
	}

	[Fact]
	public async Task ListEnrollments_WithHomeUnitIdFilter_ReturnsOnlyEnrollmentsFromRequestedUnit()
	{
		Guid branchUnitId;
		Guid hqEnrollmentId;
		Guid branchEnrollmentId;

		await using (var scope = _factory.Services.CreateAsyncScope())
		{
			var db = scope.ServiceProvider.GetRequiredService<AcademyDbContext>();
			var branchUnit = new AcademyUnit("UNIT-EN", "Filial Leste", "22333444000192");
			var plan = new Plan("Plano MultiUnidade", 220m, 0m, 1, 5);
			db.AcademyUnits.Add(branchUnit);
			db.Plans.Add(plan);

			var user1 = Guid.CreateVersion7();
			var user2 = Guid.CreateVersion7();
			db.Users.AddRange(CreateUser(user1), CreateUser(user2));

			var m1 = new Member(user1, "Matriculado Matriz", "11122233344", new DateOnly(1993, 3, 15), homeUnitId: AcademyUnit.DefaultHeadquartersId);
			var m2 = new Member(user2, "Matriculado Filial", "55566677788", new DateOnly(1992, 6, 25), homeUnitId: branchUnit.Id);
			db.Members.AddRange(m1, m2);

			var today = DateOnly.FromDateTime(DateTime.UtcNow);
			var e1 = new Enrollment(m1.Id, plan.Id, AcademyUnit.DefaultHeadquartersId, today, today.AddMonths(1), 220m);
			var e2 = new Enrollment(m2.Id, plan.Id, branchUnit.Id, today, today.AddMonths(1), 220m);
			db.Enrollments.AddRange(e1, e2);

			await db.SaveChangesAsync();
			branchUnitId = branchUnit.Id;
			hqEnrollmentId = e1.Id;
			branchEnrollmentId = e2.Id;
		}

		using var adminClient = CreateClientForRole(AppRoles.Admin);
		var response = await adminClient.GetAsync($"/api/v1/enrollments?homeUnitId={branchUnitId}");

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		var payload = await response.Content.ReadFromJsonAsync<PagedResponse<EnrollmentSummaryResponse>>();
		Assert.NotNull(payload);
		Assert.Contains(payload.Items, e => e.Id == branchEnrollmentId && e.HomeUnitId == branchUnitId);
		Assert.DoesNotContain(payload.Items, e => e.Id == hqEnrollmentId);
	}

	[Fact]
	public async Task SwaggerDocument_AcademyUnitsGroup_IncludesUnitCheckInsEndpoints()
	{
		await using var devFactory = _factory.WithWebHostBuilder(builder => builder.UseEnvironment("Development"));
		using var client = devFactory.CreateClient();

		var response = await client.GetAsync("/swagger/academy-units/swagger.json");

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		var json = await response.Content.ReadAsStringAsync();
		Assert.Contains("/api/v1/units/{unitId}/check-ins", json);
	}

	private static ApplicationUser CreateUser(Guid userId) => new()
	{
		Id = userId,
		UserName = $"ops-{userId:N}@traininapp.local",
		NormalizedUserName = $"OPS-{userId:N}@TRAININAPP.LOCAL",
		Email = $"ops-{userId:N}@traininapp.local",
		NormalizedEmail = $"OPS-{userId:N}@TRAININAPP.LOCAL",
		SecurityStamp = Guid.NewGuid().ToString()
	};

	private HttpClient CreateClientForRole(string role)
	{
		var client = _factory.CreateClient();
		var claims = new[]
		{
			new Claim(JwtRegisteredClaimNames.Sub, Guid.CreateVersion7().ToString()),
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

		client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", new JwtSecurityTokenHandler().WriteToken(token));
		return client;
	}
}
