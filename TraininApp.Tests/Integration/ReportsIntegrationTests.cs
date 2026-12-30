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

public sealed class ReportsIntegrationTests(CustomWebApplicationFactory factory) : IClassFixture<CustomWebApplicationFactory>
{
	[Fact]
	public async Task Endpoints_WithoutToken_Return401Unauthorized()
	{
		var unitId = AcademyUnit.DefaultHeadquartersId;
		using var client = factory.CreateClient();

		using var summary = await client.GetAsync($"/api/v1/reports/units/{unitId}/summary");
		using var financials = await client.GetAsync($"/api/v1/reports/units/{unitId}/financials");
		using var operations = await client.GetAsync($"/api/v1/reports/units/{unitId}/operations");

		Assert.Equal(HttpStatusCode.Unauthorized, summary.StatusCode);
		Assert.Equal(HttpStatusCode.Unauthorized, financials.StatusCode);
		Assert.Equal(HttpStatusCode.Unauthorized, operations.StatusCode);
	}

	[Fact]
	public async Task Endpoints_EnforceRbacAndAntiIdorForMemberAndProfessional()
	{
		var unitId = AcademyUnit.DefaultHeadquartersId;

		using var memberClient = CreateClientForRole(AppRoles.Member);
		using var memberSummary = await memberClient.GetAsync($"/api/v1/reports/units/{unitId}/summary");
		using var memberFinancials = await memberClient.GetAsync($"/api/v1/reports/units/{unitId}/financials");
		using var memberOperations = await memberClient.GetAsync($"/api/v1/reports/units/{unitId}/operations");

		Assert.Equal(HttpStatusCode.Forbidden, memberSummary.StatusCode);
		Assert.Equal(HttpStatusCode.Forbidden, memberFinancials.StatusCode);
		Assert.Equal(HttpStatusCode.Forbidden, memberOperations.StatusCode);

		using var professionalClient = CreateClientForRole(AppRoles.Professional);
		using var profSummary = await professionalClient.GetAsync($"/api/v1/reports/units/{unitId}/summary");
		using var profFinancials = await professionalClient.GetAsync($"/api/v1/reports/units/{unitId}/financials");
		using var profOperations = await professionalClient.GetAsync($"/api/v1/reports/units/{unitId}/operations");

		Assert.Equal(HttpStatusCode.Forbidden, profSummary.StatusCode);
		Assert.Equal(HttpStatusCode.Forbidden, profFinancials.StatusCode);
		Assert.Equal(HttpStatusCode.OK, profOperations.StatusCode);
	}
	[Fact]
	public async Task Admin_CanQueryFinancialsAndOperationsReports_PreservingHistoricalUnitIdentity()
	{
		var utcNow = DateTime.UtcNow;
		var today = DateOnly.FromDateTime(utcNow);

		var unitA = new AcademyUnit($"UN-A-{Guid.NewGuid():N}"[..10], "Unidade A", $"{Random.Shared.Next(10000000, 99999999)}000181");
		var unitB = new AcademyUnit($"UN-B-{Guid.NewGuid():N}"[..10], "Unidade B", $"{Random.Shared.Next(10000000, 99999999)}000192");

		var member = new Member(Guid.CreateVersion7(), "Aluno Relatorio", $"REL-{Guid.NewGuid():N}"[..14], new DateOnly(1992, 3, 10), homeUnitId: unitA.Id);
		member.SignParQ(utcNow);
		var plan = new Plan($"Plano Relatorio {Guid.NewGuid():N}", 200m, 0m, 1, 5);
		var enrollment = new Enrollment(member.Id, plan.Id, unitA.Id, today, today.AddMonths(1), 200m);

		var paidInUnitA = new Installment(enrollment.Id, unitA.Id, 1, today, 200m);
		paidInUnitA.Settle(EPaymentMethod.Pix, utcNow);
		enrollment.Installments.Add(paidInUnitA);

		member.ChangeHomeUnit(unitB.Id, utcNow);
		enrollment.ChangeHomeUnit(unitB.Id, utcNow);

		await using (var scope = factory.Services.CreateAsyncScope())
		{
			var db = scope.ServiceProvider.GetRequiredService<AcademyDbContext>();
			db.AcademyUnits.AddRange(unitA, unitB);
			db.Members.Add(member);
			db.Plans.Add(plan);
			db.Enrollments.Add(enrollment);
			db.TimelineEntries.Add(new TimelineEntry(
				member.Id,
				null,
				"MemberHomeUnitTransferred",
				"Unidade do membro transferida",
				$"A unidade de origem do membro foi transferida de '{unitA.Id}' para '{unitB.Id}'.",
				utcNow,
				unitB.Id,
				"AcademyUnit"));
			await db.SaveChangesAsync();
		}

		using var adminClient = CreateClientForRole(AppRoles.Admin);
		var rangeQuery = $"?fromDate={today:yyyy-MM-dd}&toDate={today:yyyy-MM-dd}";

		using var finUnitAClient = CreateClientForRole(AppRoles.Admin);
		using var finUnitAResponse = await finUnitAClient.GetAsync($"/api/v1/reports/units/{unitA.Id}/financials{rangeQuery}");
		Assert.Equal(HttpStatusCode.OK, finUnitAResponse.StatusCode);
		using var finUnitADoc = JsonDocument.Parse(await finUnitAResponse.Content.ReadAsStringAsync());
		Assert.Equal(200m, finUnitADoc.RootElement.GetProperty("totalSettledRevenue").GetDecimal());

		using var finUnitBClient = CreateClientForRole(AppRoles.Admin);
		using var finUnitBResponse = await finUnitBClient.GetAsync($"/api/v1/reports/units/{unitB.Id}/financials{rangeQuery}");
		Assert.Equal(HttpStatusCode.OK, finUnitBResponse.StatusCode);
		using var finUnitBDoc = JsonDocument.Parse(await finUnitBResponse.Content.ReadAsStringAsync());
		Assert.Equal(0m, finUnitBDoc.RootElement.GetProperty("totalSettledRevenue").GetDecimal());

		using var opsUnitAClient = CreateClientForRole(AppRoles.Admin);
		using var opsUnitAResponse = await opsUnitAClient.GetAsync($"/api/v1/reports/units/{unitA.Id}/operations{rangeQuery}");
		Assert.Equal(HttpStatusCode.OK, opsUnitAResponse.StatusCode);
		using var opsUnitADoc = JsonDocument.Parse(await opsUnitAResponse.Content.ReadAsStringAsync());
		Assert.Equal(1, opsUnitADoc.RootElement.GetProperty("outboundTransfersCount").GetInt32());
	}

	[Fact]
	public async Task Endpoints_WhenUnitDoesNotExistOrDateRangeInvalid_Return404And400()
	{
		using var adminClient = CreateClientForRole(AppRoles.Admin);
		var nonExistentUnitId = Guid.CreateVersion7();

		using var notFoundResponse = await adminClient.GetAsync($"/api/v1/reports/units/{nonExistentUnitId}/financials");
		Assert.Equal(HttpStatusCode.NotFound, notFoundResponse.StatusCode);

		using var badRangeResponse = await adminClient.GetAsync($"/api/v1/reports/units/{AcademyUnit.DefaultHeadquartersId}/operations?fromDate=2026-08-20&toDate=2026-08-10");
		Assert.Equal(HttpStatusCode.BadRequest, badRangeResponse.StatusCode);
	}

	private HttpClient CreateClientForRole(string role, Guid? userId = null)
	{
		var client = factory.CreateClient();
		var claims = new[]
		{
			new Claim(JwtRegisteredClaimNames.Sub, (userId ?? Guid.CreateVersion7()).ToString()),
			new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
			new Claim("role", role)
		};
		var key = new SymmetricSecurityKey(System.Text.Encoding.UTF8.GetBytes("test-signing-key-with-at-least-32-characters"));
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