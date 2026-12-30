using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using TraininApp.Application.Features.AcademyUnits;
using TraininApp.Application.Features.Enrollments;
using TraininApp.Application.Features.Members;
using TraininApp.Domain.Entities;
using TraininApp.Domain.Enums;
using TraininApp.Domain.Services;
using TraininApp.Infrastructure.Authentication;
using TraininApp.Infrastructure.Persistence;
using TraininApp.Infrastructure.Repositories;
using TraininApp.Infrastructure.Services;
using Xunit;

namespace TraininApp.Tests.Integration;

public sealed class MultiUnitFinancialEndToEndTests(CustomWebApplicationFactory factory) : IClassFixture<CustomWebApplicationFactory>
{
	[Fact]
	public async Task FullLifecycle_EnrollmentSettleTransferSwitchPlan_PreservesHistoricalUnitRevenueAndOperationalHistory()
	{
		var utcNow = DateTime.UtcNow;
		var today = DateOnly.FromDateTime(utcNow);

		var unitA = new AcademyUnit($"E2E-A-{Guid.NewGuid():N}"[..10], "Unidade Matriz E2E", $"{Random.Shared.Next(10000000, 99999999)}000181");
		var unitB = new AcademyUnit($"E2E-B-{Guid.NewGuid():N}"[..10], "Unidade Filial E2E", $"{Random.Shared.Next(10000000, 99999999)}000192");

		var member = new Member(
			userId: Guid.CreateVersion7(),
			name: "Aluno Ciclo Completo",
			taxId: $"E2E-{Guid.NewGuid():N}"[..14],
			birthDate: new DateOnly(1993, 4, 18),
			homeUnitId: unitA.Id);
		member.SignParQ(utcNow);

		var initialPlan = new Plan($"Plano Trimestral E2E {Guid.NewGuid():N}", monthlyBaseAmount: 180m, enrollmentFee: 40m, durationMonths: 3, daysPerWeek: 5);
		var upgradedPlan = new Plan($"Plano Semestral E2E {Guid.NewGuid():N}", monthlyBaseAmount: 250m, enrollmentFee: 50m, durationMonths: 6, daysPerWeek: 7);

		await using (var scope = factory.Services.CreateAsyncScope())
		{
			var db = scope.ServiceProvider.GetRequiredService<AcademyDbContext>();
			db.AcademyUnits.AddRange(unitA, unitB);
			db.Members.Add(member);
			db.Plans.AddRange(initialPlan, upgradedPlan);
			await db.SaveChangesAsync();
		}

		// 1. Cria matrícula na Unidade A (gera 3 parcelas com UnitId = unitA: 220, 180, 180)
		using var enrollClient = CreateClientForRole(AppRoles.Admin);
		var createPayload = JsonSerializer.Serialize(new
		{
			memberId = member.Id,
			planId = initialPlan.Id,
			startDate = today.ToString("yyyy-MM-dd")
		});
		using var createResponse = await enrollClient.PostAsync("/api/v1/enrollments", Json(createPayload));
		Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);

		using var createDoc = JsonDocument.Parse(await createResponse.Content.ReadAsStringAsync());
		var enrollmentId = createDoc.RootElement.GetProperty("id").GetGuid();
		var installments = createDoc.RootElement.GetProperty("installments").EnumerateArray().ToList();
		Assert.Equal(3, installments.Count);
		var firstInstallmentId = installments[0].GetProperty("id").GetGuid();
		var secondInstallmentId = installments[1].GetProperty("id").GetGuid();

		// 2. Liquida 1ª parcela (220m) enquanto aluno ainda está na Unidade A
		using var settle1Client = CreateClientForRole(AppRoles.Admin);
		settle1Client.DefaultRequestHeaders.Add("Idempotency-Key", $"e2e-settle1-{Guid.NewGuid():N}");
		using var settle1Response = await settle1Client.PostAsync(
			$"/api/v1/installments/{firstInstallmentId}/settle",
			Json(JsonSerializer.Serialize(new { paymentMethod = (int)EPaymentMethod.Pix })));
		Assert.Equal(HttpStatusCode.OK, settle1Response.StatusCode);
		// 3. Transfere aluno da Unidade A para a Unidade B
		using var transferClient = CreateClientForRole(AppRoles.Admin);
		using var transferResponse = await transferClient.PatchAsync(
			$"/api/v1/members/{member.Id}/home-unit",
			Json(JsonSerializer.Serialize(new { targetHomeUnitId = unitB.Id })));
		Assert.Equal(HttpStatusCode.OK, transferResponse.StatusCode);

		// 4. Liquida 2ª parcela (180m) da matrícula antiga após transferência -> deve manter UnitId = unitA
		using var settle2Client = CreateClientForRole(AppRoles.Admin);
		settle2Client.DefaultRequestHeaders.Add("Idempotency-Key", $"e2e-settle2-{Guid.NewGuid():N}");
		using var settle2Response = await settle2Client.PostAsync(
			$"/api/v1/installments/{secondInstallmentId}/settle",
			Json(JsonSerializer.Serialize(new { paymentMethod = (int)EPaymentMethod.CreditCard })));
		Assert.Equal(HttpStatusCode.OK, settle2Response.StatusCode);

		using var settle2Doc = JsonDocument.Parse(await settle2Response.Content.ReadAsStringAsync());
		Assert.Equal(unitA.Id, settle2Doc.RootElement.GetProperty("unitId").GetGuid());

		// 5. Troca de plano já na Unidade B (cancela 3ª parcela de A e gera 6 novas parcelas em B)
		using var switchClient = CreateClientForRole(AppRoles.Admin);
		using var switchResponse = await switchClient.PostAsync(
			$"/api/v1/enrollments/{enrollmentId}/switch-plan",
			Json(JsonSerializer.Serialize(new { newPlanId = upgradedPlan.Id, waiveEnrollmentFee = false })));
		Assert.Equal(HttpStatusCode.Created, switchResponse.StatusCode);

		using var switchDoc = JsonDocument.Parse(await switchResponse.Content.ReadAsStringAsync());
		Assert.Equal(unitB.Id, switchDoc.RootElement.GetProperty("homeUnitId").GetGuid());
		var newInstallments = switchDoc.RootElement.GetProperty("installments").EnumerateArray().ToList();
		Assert.Equal(6, newInstallments.Count);
		Assert.All(newInstallments, i => Assert.Equal(unitB.Id, i.GetProperty("unitId").GetGuid()));

		// 6. Valida relatórios financeiros e operacionais consolidados de A e B
		var rangeQuery = $"?fromDate={today:yyyy-MM-dd}&toDate={today:yyyy-MM-dd}";

		using var finAClient = CreateClientForRole(AppRoles.Admin);
		using var finAResponse = await finAClient.GetAsync($"/api/v1/reports/units/{unitA.Id}/financials{rangeQuery}");
		Assert.Equal(HttpStatusCode.OK, finAResponse.StatusCode);
		using var finADoc = JsonDocument.Parse(await finAResponse.Content.ReadAsStringAsync());
		Assert.Equal(400m, finADoc.RootElement.GetProperty("totalSettledRevenue").GetDecimal());
		Assert.Equal(0m, finADoc.RootElement.GetProperty("totalPendingRevenue").GetDecimal());

		var fullCycleRangeQuery = $"?fromDate={today:yyyy-MM-dd}&toDate={today.AddMonths(6):yyyy-MM-dd}";
		using var finBClient = CreateClientForRole(AppRoles.Admin);
		using var finBResponse = await finBClient.GetAsync($"/api/v1/reports/units/{unitB.Id}/financials{fullCycleRangeQuery}");
		Assert.Equal(HttpStatusCode.OK, finBResponse.StatusCode);
		using var finBDoc = JsonDocument.Parse(await finBResponse.Content.ReadAsStringAsync());
		Assert.Equal(0m, finBDoc.RootElement.GetProperty("totalSettledRevenue").GetDecimal());
		Assert.Equal(1550m, finBDoc.RootElement.GetProperty("totalPendingRevenue").GetDecimal());

		using var opsBClient = CreateClientForRole(AppRoles.Admin);
		using var opsBResponse = await opsBClient.GetAsync($"/api/v1/reports/units/{unitB.Id}/operations{rangeQuery}");
		Assert.Equal(HttpStatusCode.OK, opsBResponse.StatusCode);
		using var opsBDoc = JsonDocument.Parse(await opsBResponse.Content.ReadAsStringAsync());
		Assert.Equal(1, opsBDoc.RootElement.GetProperty("inboundTransfersCount").GetInt32());
		Assert.Equal(1, opsBDoc.RootElement.GetProperty("activeEnrollmentsCount").GetInt32());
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