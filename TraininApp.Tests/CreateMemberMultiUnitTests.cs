using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Moq;
using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Reflection;
using System.Security.Claims;
using System.Text;
using TraininApp.API.Contracts;
using TraininApp.API.Contracts.Members;
using TraininApp.API.Controllers;
using TraininApp.API.Options;
using TraininApp.Application.Common;
using TraininApp.Application.DTOs;
using TraininApp.Application.Interfaces;
using TraininApp.Domain.Entities;
using TraininApp.Infrastructure.Authentication;
using TraininApp.Infrastructure.Persistence;
using TraininApp.Tests.Integration;
using Xunit;

namespace TraininApp.Tests;

public sealed class CreateMemberMultiUnitTests : IAsyncLifetime
{
	private readonly string _connectionString;
	private readonly SqliteConnection _keeperConnection;
	private readonly UnitCheckInsIntegrationTests.RelationalCheckInWebApplicationFactory _factory;

	public CreateMemberMultiUnitTests()
	{
		_connectionString = $"Data Source=file:createmember_{Guid.NewGuid():N}?mode=memory&cache=shared";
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
	public async Task CreateMember_WithActiveHomeUnit_Returns201AndPersistsTargetUnit()
	{
		Guid branchUnitId;
		await using (var scope = _factory.Services.CreateAsyncScope())
		{
			var db = scope.ServiceProvider.GetRequiredService<AcademyDbContext>();
			var branchUnit = new AcademyUnit("UNIT-SP", "Filial Jardins", "11222333000181");
			db.AcademyUnits.Add(branchUnit);
			await db.SaveChangesAsync();
			branchUnitId = branchUnit.Id;
		}

		using var adminClient = CreateClientForRole(AppRoles.Admin);
		var request = new CreateMemberRequest(
			UserName: $"aluno.filial.{Guid.NewGuid():N}"[..24],
			Email: $"aluno.{Guid.NewGuid():N}@traininapp.local",
			MobilePhone: "51999998888",
			Password: "Password@123",
			Name: "Carlos Filial",
			TaxId: "52998224725",
			BirthDate: new DateOnly(1993, 7, 15),
			GuardianName: null,
			GuardianTaxId: null,
			HomeUnitId: branchUnitId);

		var response = await adminClient.PostAsJsonAsync("/api/v1/members", request);

		Assert.Equal(HttpStatusCode.Created, response.StatusCode);
		var payload = await response.Content.ReadFromJsonAsync<MemberResponse>();
		Assert.NotNull(payload);
		Assert.Equal(branchUnitId, payload.HomeUnitId);

		await using var verifyScope = _factory.Services.CreateAsyncScope();
		var verifyDb = verifyScope.ServiceProvider.GetRequiredService<AcademyDbContext>();
		var persisted = await verifyDb.Members.SingleAsync(m => m.Id == payload.Id);
		Assert.Equal(branchUnitId, persisted.HomeUnitId);
	}

	[Fact]
	public async Task CreateMember_WithoutHomeUnit_Returns201AndDefaultsToHeadquarters()
	{
		using var adminClient = CreateClientForRole(AppRoles.Admin);
		var request = new CreateMemberRequest(
			UserName: $"aluno.matriz.{Guid.NewGuid():N}"[..24],
			Email: $"matriz.{Guid.NewGuid():N}@traininapp.local",
			MobilePhone: "51999997777",
			Password: "Password@123",
			Name: "Ana Matriz",
			TaxId: "11144477735",
			BirthDate: new DateOnly(1996, 2, 10),
			GuardianName: null,
			GuardianTaxId: null);

		var response = await adminClient.PostAsJsonAsync("/api/v1/members", request);

		Assert.Equal(HttpStatusCode.Created, response.StatusCode);
		var payload = await response.Content.ReadFromJsonAsync<MemberResponse>();
		Assert.NotNull(payload);
		Assert.Equal(AcademyUnit.DefaultHeadquartersId, payload.HomeUnitId);

		await using var verifyScope = _factory.Services.CreateAsyncScope();
		var verifyDb = verifyScope.ServiceProvider.GetRequiredService<AcademyDbContext>();
		var persisted = await verifyDb.Members.SingleAsync(m => m.Id == payload.Id);
		Assert.Equal(AcademyUnit.DefaultHeadquartersId, persisted.HomeUnitId);
	}
	[Fact]
	public async Task CreateMember_WithInactiveHomeUnit_Returns409Conflict()
	{
		Guid inactiveUnitId;
		await using (var scope = _factory.Services.CreateAsyncScope())
		{
			var db = scope.ServiceProvider.GetRequiredService<AcademyDbContext>();
			var inactiveUnit = new AcademyUnit("UNIT-INA", "Filial Desativada", "22333444000192");
			inactiveUnit.Deactivate(DateTime.UtcNow);
			db.AcademyUnits.Add(inactiveUnit);
			await db.SaveChangesAsync();
			inactiveUnitId = inactiveUnit.Id;
		}

		using var adminClient = CreateClientForRole(AppRoles.Admin);
		var request = new CreateMemberRequest(
			UserName: $"aluno.inativa.{Guid.NewGuid():N}"[..24],
			Email: $"inativa.{Guid.NewGuid():N}@traininapp.local",
			MobilePhone: "51999996666",
			Password: "Password@123",
			Name: "Pedro Inativo",
			TaxId: "39053344705",
			BirthDate: new DateOnly(1991, 11, 5),
			GuardianName: null,
			GuardianTaxId: null,
			HomeUnitId: inactiveUnitId);

		var response = await adminClient.PostAsJsonAsync("/api/v1/members", request);

		Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
	}

	[Fact]
	public async Task CreateMember_WithNonExistentHomeUnit_Returns404NotFound()
	{
		using var adminClient = CreateClientForRole(AppRoles.Admin);
		var request = new CreateMemberRequest(
			UserName: $"aluno.missing.{Guid.NewGuid():N}"[..24],
			Email: $"missing.{Guid.NewGuid():N}@traininapp.local",
			MobilePhone: "51999995555",
			Password: "Password@123",
			Name: "Lucas Inexistente",
			TaxId: "71428793860",
			BirthDate: new DateOnly(1990, 4, 22),
			GuardianName: null,
			GuardianTaxId: null,
			HomeUnitId: Guid.CreateVersion7());

		var response = await adminClient.PostAsJsonAsync("/api/v1/members", request);

		Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
	}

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