using Microsoft.AspNetCore.Hosting;
using Microsoft.Data.Sqlite;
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
using TraininApp.Infrastructure.Authentication;
using TraininApp.Infrastructure.Persistence;
using Xunit;

namespace TraininApp.Tests.Integration;

public sealed class Epic13HttpEndToEndTests : IAsyncLifetime
{
	private readonly string connectionString;
	private readonly SqliteConnection keeperConnection;
	private readonly UnitCheckInsIntegrationTests.RelationalCheckInWebApplicationFactory factory;

	public Epic13HttpEndToEndTests()
	{
		connectionString = $"Data Source=file:epic13_e2e_{Guid.NewGuid():N}?mode=memory&cache=shared";
		keeperConnection = new SqliteConnection(connectionString);
		keeperConnection.Open();
		factory = new UnitCheckInsIntegrationTests.RelationalCheckInWebApplicationFactory(connectionString);
	}

	public async Task InitializeAsync()
	{
		using var scope = factory.Services.CreateScope();
		var db = scope.ServiceProvider.GetRequiredService<AcademyDbContext>();
		await db.Database.EnsureCreatedAsync();
	}

	public async Task DisposeAsync()
	{
		await factory.DisposeAsync();
		await keeperConnection.DisposeAsync();
	}

	[Fact]
	public async Task GetNetworkSummary_EnforcesRbacDateValidationAndReturnsConsolidatedRanking()
	{
		var utcNow = DateTime.UtcNow;

		var unitLeader = new AcademyUnit("NET-TOP", "Unidade Lider Rede", "11122233000181");
		var unitSecond = new AcademyUnit("NET-SEC", "Unidade Segunda Rede", "44455566000192");
		var todayLocal = unitLeader.GetLocalDate(new DateTimeOffset(utcNow));

		var user = CreateUser($"net-e2e-{Guid.NewGuid():N}@example.test");
		var member = new Member(user.Id, "Aluno Rede E2E", $"NET-{Guid.NewGuid():N}"[..14], new DateOnly(1993, 6, 15), homeUnitId: unitLeader.Id);
		member.SignParQ(utcNow);

		var plan = new Plan($"Plano Rede E2E {Guid.NewGuid():N}", 500m, 0m, 2, 5);
		var enrollment = new Enrollment(member.Id, plan.Id, unitLeader.Id, todayLocal, todayLocal.AddMonths(2), 500m);

		var paidLeader = new Installment(enrollment.Id, unitLeader.Id, 1, todayLocal, 700m);
		paidLeader.Settle(EPaymentMethod.Pix, utcNow);
		var paidSecond = new Installment(enrollment.Id, unitSecond.Id, 2, todayLocal, 300m);
		paidSecond.Settle(EPaymentMethod.CreditCard, utcNow);
		enrollment.Installments.Add(paidLeader);
		enrollment.Installments.Add(paidSecond);

		await using (var scope = factory.Services.CreateAsyncScope())
		{
			var db = scope.ServiceProvider.GetRequiredService<AcademyDbContext>();
			db.Users.Add(user);
			db.AcademyUnits.AddRange(unitLeader, unitSecond);
			db.Members.Add(member);
			db.Plans.Add(plan);
			db.Enrollments.Add(enrollment);
			await db.SaveChangesAsync();
		}

		// 1. Sem token => 401 Unauthorized
		using var anonymousClient = factory.CreateClient();
		using var unauthResponse = await anonymousClient.GetAsync("/api/v1/reports/network/summary");
		Assert.Equal(HttpStatusCode.Unauthorized, unauthResponse.StatusCode);

		// 2. Member e Professional => 403 Forbidden
		using var memberClient = CreateClientForRole(AppRoles.Member);
		using var memberResponse = await memberClient.GetAsync("/api/v1/reports/network/summary");
		Assert.Equal(HttpStatusCode.Forbidden, memberResponse.StatusCode);

		using var profClient = CreateClientForRole(AppRoles.Professional);
		using var profResponse = await profClient.GetAsync("/api/v1/reports/network/summary");
		Assert.Equal(HttpStatusCode.Forbidden, profResponse.StatusCode);

		// 3. Admin com intervalo inválido => 400 BadRequest
		using var adminClient = CreateClientForRole(AppRoles.Admin);
		using var badRangeResponse = await adminClient.GetAsync("/api/v1/reports/network/summary?fromDate=2026-08-20&toDate=2026-08-10");
		Assert.Equal(HttpStatusCode.BadRequest, badRangeResponse.StatusCode);

		// 4. Admin com intervalo válido => 200 OK com ranking consolidado
		var rangeQuery = $"?fromDate={todayLocal:yyyy-MM-dd}&toDate={todayLocal:yyyy-MM-dd}";
		using var okResponse = await adminClient.GetAsync($"/api/v1/reports/network/summary{rangeQuery}");
		Assert.Equal(HttpStatusCode.OK, okResponse.StatusCode);

		using var doc = JsonDocument.Parse(await okResponse.Content.ReadAsStringAsync());
		Assert.Equal(1000m, doc.RootElement.GetProperty("totalSettledRevenue").GetDecimal());
		var ranking = doc.RootElement.GetProperty("unitsRanking").EnumerateArray().ToList();
		Assert.True(ranking.Count >= 2);
		Assert.Equal("NET-TOP", ranking[0].GetProperty("unitCode").GetString());
		Assert.Equal(70.00m, ranking[0].GetProperty("revenueSharePercentage").GetDecimal());
		Assert.Equal("NET-SEC", ranking[1].GetProperty("unitCode").GetString());
		Assert.Equal(30.00m, ranking[1].GetProperty("revenueSharePercentage").GetDecimal());
	}
	[Fact]
	public async Task AcademyUnits_CreateAndUpdateWithOperationalGovernance_PersistsAndValidatesRules()
	{
		using var adminClient = CreateClientForRole(AppRoles.Admin);

		// 1. Criação com governança operacional completa
		var createPayload = JsonSerializer.Serialize(new
		{
			code = $"GOV-{Guid.NewGuid():N}"[..10],
			name = "Unidade Governanca HTTP",
			taxId = $"{Random.Shared.Next(10000000, 99999999)}000181",
			timeZoneId = "America/Sao_Paulo",
			openingTime = "06:00:00",
			closingTime = "22:30:00",
			maxSimultaneousCapacity = 40,
			defaultSessionDurationMinutes = 75
		});

		using var createResponse = await adminClient.PostAsync("/api/v1/academy-units", Json(createPayload));
		Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);

		using var createDoc = JsonDocument.Parse(await createResponse.Content.ReadAsStringAsync());
		var unitId = createDoc.RootElement.GetProperty("id").GetGuid();
		Assert.Equal("06:00:00", createDoc.RootElement.GetProperty("openingTime").GetString());
		Assert.Equal("22:30:00", createDoc.RootElement.GetProperty("closingTime").GetString());
		Assert.Equal(40, createDoc.RootElement.GetProperty("maxSimultaneousCapacity").GetInt32());
		Assert.Equal(75, createDoc.RootElement.GetProperty("defaultSessionDurationMinutes").GetInt32());

		// 2. Atualização dos limites operacionais via PUT
		var updatePayload = JsonSerializer.Serialize(new
		{
			code = createDoc.RootElement.GetProperty("code").GetString(),
			name = "Unidade Governanca Atualizada",
			taxId = createDoc.RootElement.GetProperty("taxId").GetString(),
			timeZoneId = "America/Sao_Paulo",
			openingTime = "07:00:00",
			closingTime = "21:00:00",
			maxSimultaneousCapacity = 25,
			defaultSessionDurationMinutes = 60
		});

		using var updateResponse = await adminClient.PutAsync($"/api/v1/academy-units/{unitId}", Json(updatePayload));
		Assert.Equal(HttpStatusCode.OK, updateResponse.StatusCode);

		using var updateDoc = JsonDocument.Parse(await updateResponse.Content.ReadAsStringAsync());
		Assert.Equal("07:00:00", updateDoc.RootElement.GetProperty("openingTime").GetString());
		Assert.Equal("21:00:00", updateDoc.RootElement.GetProperty("closingTime").GetString());
		Assert.Equal(25, updateDoc.RootElement.GetProperty("maxSimultaneousCapacity").GetInt32());
		Assert.Equal(60, updateDoc.RootElement.GetProperty("defaultSessionDurationMinutes").GetInt32());

		// 3. Payload inválido (abertura >= fechamento) => 400 BadRequest
		var invalidPayload = JsonSerializer.Serialize(new
		{
			code = createDoc.RootElement.GetProperty("code").GetString(),
			name = "Unidade Invalida",
			taxId = createDoc.RootElement.GetProperty("taxId").GetString(),
			timeZoneId = "America/Sao_Paulo",
			openingTime = "22:00:00",
			closingTime = "06:00:00"
		});

		using var invalidResponse = await adminClient.PutAsync($"/api/v1/academy-units/{unitId}", Json(invalidPayload));
		Assert.Equal(HttpStatusCode.BadRequest, invalidResponse.StatusCode);
	}

	[Fact]
	public async Task PostCheckIn_WhenUnitIsClosedOrCapacityExceeded_Returns422UnprocessableEntityWithDomainCode()
	{
		var utcNow = DateTimeOffset.UtcNow;

		// Unidade configurada para estar sempre fechada no instante atual (janela de 1 minuto em outro horário do dia)
		var localNow = TimeZoneInfo.ConvertTime(utcNow, TimeZoneInfo.FindSystemTimeZoneById(AcademyUnit.DefaultTimeZoneId));
		var closedOpenTime = localNow.Hour >= 12 ? new TimeOnly(6, 0) : new TimeOnly(18, 0);
		var closedCloseTime = closedOpenTime.AddMinutes(30);

		var closedUnit = new AcademyUnit(
			$"CLS-{Guid.NewGuid():N}"[..10],
			"Unidade Fechada HTTP",
			$"{Random.Shared.Next(10000000, 99999999)}000181",
			AcademyUnit.DefaultTimeZoneId,
			openingTime: closedOpenTime,
			closingTime: closedCloseTime);

		// Unidade aberta agora (00:00 às 23:59), mas com capacidade máxima = 1
		var fullUnit = new AcademyUnit(
			$"CAP-{Guid.NewGuid():N}"[..10],
			"Unidade Lotada HTTP",
			$"{Random.Shared.Next(10000000, 99999999)}000192",
			AcademyUnit.DefaultTimeZoneId,
			openingTime: new TimeOnly(0, 0),
			closingTime: new TimeOnly(23, 59),
			maxSimultaneousCapacity: 1);

		var user1 = CreateUser($"gov-m1-{Guid.NewGuid():N}@example.test");
		var user2 = CreateUser($"gov-m2-{Guid.NewGuid():N}@example.test");
		var member1 = new Member(user1.Id, "Aluno Gov 1", $"GV1-{Guid.NewGuid():N}"[..14], new DateOnly(1994, 1, 10), homeUnitId: fullUnit.Id);
		var member2 = new Member(user2.Id, "Aluno Gov 2", $"GV2-{Guid.NewGuid():N}"[..14], new DateOnly(1995, 2, 20), homeUnitId: fullUnit.Id);
		member1.SignParQ(utcNow.UtcDateTime);
		member2.SignParQ(utcNow.UtcDateTime);

		var plan = new Plan($"Plano Gov HTTP {Guid.NewGuid():N}", 200m, 0m, 1, 5, accessScope: EPlanAccessScope.Network);
		var todayLocal = fullUnit.GetLocalDate(utcNow);
		var enr1 = new Enrollment(member1.Id, plan.Id, fullUnit.Id, todayLocal, todayLocal.AddMonths(1), 200m);
		var enr2 = new Enrollment(member2.Id, plan.Id, fullUnit.Id, todayLocal, todayLocal.AddMonths(1), 200m);

		await using (var scope = factory.Services.CreateAsyncScope())
		{
			var db = scope.ServiceProvider.GetRequiredService<AcademyDbContext>();
			db.Users.AddRange(user1, user2);
			db.AcademyUnits.AddRange(closedUnit, fullUnit);
			db.Members.AddRange(member1, member2);
			db.Plans.Add(plan);
			db.Enrollments.AddRange(enr1, enr2);
			await db.SaveChangesAsync();
		}

		using var adminClient = CreateClientForRole(AppRoles.Admin);

		// 1. Tentativa em unidade fechada => 422 UnprocessableEntity com title = "unit_closed"
		using var closedResp = await adminClient.PostAsync(
			$"/api/v1/units/{closedUnit.Id}/check-ins",
			Json(JsonSerializer.Serialize(new { memberId = member1.Id })));
		Assert.Equal(HttpStatusCode.UnprocessableEntity, closedResp.StatusCode);
		using var closedDoc = JsonDocument.Parse(await closedResp.Content.ReadAsStringAsync());
		Assert.Equal("unit_closed", closedDoc.RootElement.GetProperty("title").GetString());

		// 2. Primeiro aluno ocupa a única vaga (1/1) => 201 Created
		using var firstResp = await adminClient.PostAsync(
			$"/api/v1/units/{fullUnit.Id}/check-ins",
			Json(JsonSerializer.Serialize(new { memberId = member1.Id })));
		Assert.Equal(HttpStatusCode.Created, firstResp.StatusCode);

		// 3. Segundo aluno tenta entrar na unidade lotada => 422 UnprocessableEntity com title = "unit_capacity_exceeded"
		using var fullResp = await adminClient.PostAsync(
			$"/api/v1/units/{fullUnit.Id}/check-ins",
			Json(JsonSerializer.Serialize(new { memberId = member2.Id })));
		Assert.Equal(HttpStatusCode.UnprocessableEntity, fullResp.StatusCode);
		using var fullDoc = JsonDocument.Parse(await fullResp.Content.ReadAsStringAsync());
		Assert.Equal("unit_capacity_exceeded", fullDoc.RootElement.GetProperty("title").GetString());
	}

	[Fact]
	public async Task Swagger_ReportsAndAcademyUnitsDocuments_ExposeEpic13EndpointsAndSchemas()
	{
		using var devFactory = factory.WithWebHostBuilder(builder => builder.UseEnvironment("Development"));
		using var client = devFactory.CreateClient();

		using var reportsSwagger = await client.GetAsync("/swagger/reports/swagger.json");
		Assert.Equal(HttpStatusCode.OK, reportsSwagger.StatusCode);
		var reportsJson = await reportsSwagger.Content.ReadAsStringAsync();
		Assert.Contains("/api/v1/reports/network/summary", reportsJson, StringComparison.Ordinal);

		using var unitsSwagger = await client.GetAsync("/swagger/academy-units/swagger.json");
		Assert.Equal(HttpStatusCode.OK, unitsSwagger.StatusCode);
		var unitsJson = await unitsSwagger.Content.ReadAsStringAsync();
		Assert.Contains("maxSimultaneousCapacity", unitsJson, StringComparison.Ordinal);
		Assert.Contains("defaultSessionDurationMinutes", unitsJson, StringComparison.Ordinal);
	}


	private static ApplicationUser CreateUser(string email) => new()
	{
		Id = Guid.CreateVersion7(),
		UserName = email,
		NormalizedUserName = email.ToUpperInvariant(),
		Email = email,
		NormalizedEmail = email.ToUpperInvariant(),
		FirstName = "Test",
		LastName = "Epic13",
		EmailConfirmed = true,
		SecurityStamp = Guid.NewGuid().ToString("N")
	};

	private HttpClient CreateClientForRole(string role, Guid? userId = null)
	{
		var client = factory.CreateClient();
		var claims = new[]
		{
			new Claim(JwtRegisteredClaimNames.Sub, (userId ?? Guid.CreateVersion7()).ToString()),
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

	private static StringContent Json(string value) => new(value, Encoding.UTF8, "application/json");
}
