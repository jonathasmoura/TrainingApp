using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using System.Data.Common;
using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using TraininApp.Domain.Entities;
using TraininApp.Domain.Enums;
using Microsoft.Extensions.DependencyInjection.Extensions;
using TraininApp.Infrastructure.Persistence;
using Xunit;

namespace TraininApp.Tests.Integration;

public sealed class UnitExecutiveReportsTests : IAsyncLifetime
{
	private readonly string connectionString;
	private readonly SqliteConnection keeperConnection;
	private readonly RelationalReportsWebApplicationFactory factory;

	public UnitExecutiveReportsTests()
	{
		connectionString = $"Data Source=file:reports_{Guid.NewGuid():N}?mode=memory&cache=shared";
		keeperConnection = new SqliteConnection(connectionString);
		keeperConnection.Open();
		factory = new RelationalReportsWebApplicationFactory(connectionString);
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
	public async Task GetUnitSummary_AsAdmin_ReturnsExactMetricsFilteredByPeriodAndIsolatedByUnit()
	{
		var seeded = await SeedMultiUnitReportScenarioAsync();

		using var adminClient = CreateClientForRole("Admin");
		using var response = await adminClient.GetAsync(
			$"/api/v1/reports/units/{seeded.TargetUnitId}/summary?fromDate=2026-11-01&toDate=2026-11-30");

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);

		using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
		var root = doc.RootElement;

		Assert.Equal(seeded.TargetUnitId, root.GetProperty("unitId").GetGuid());
		Assert.Equal("2026-11-01", root.GetProperty("fromDate").GetString());
		Assert.Equal("2026-11-30", root.GetProperty("toDate").GetString());
		Assert.Equal(1, root.GetProperty("activeEnrollmentsCount").GetInt32());
		Assert.Equal(1, root.GetProperty("frozenEnrollmentsCount").GetInt32());
		Assert.Equal(249.90m, root.GetProperty("settledRevenue").GetDecimal());
		Assert.Equal(180.50m, root.GetProperty("pendingRevenue").GetDecimal());
		Assert.Equal(95.25m, root.GetProperty("overdueRevenue").GetDecimal());
		Assert.Equal(2, root.GetProperty("checkInsCount").GetInt32());
	}

	[Fact]
	public async Task GetUnitSummary_InvalidDateRange_ReturnsBadRequest400()
	{
		var seeded = await SeedMultiUnitReportScenarioAsync();

		using var adminClient = CreateClientForRole("Admin");

		// fromDate > toDate
		using var invertedResponse = await adminClient.GetAsync(
			$"/api/v1/reports/units/{seeded.TargetUnitId}/summary?fromDate=2026-12-01&toDate=2026-11-01");
		await AssertProblemDetailsAsync(invertedResponse, HttpStatusCode.BadRequest);

		// Apenas fromDate sem toDate
		using var partialResponse = await adminClient.GetAsync(
			$"/api/v1/reports/units/{seeded.TargetUnitId}/summary?fromDate=2026-11-01");
		await AssertProblemDetailsAsync(partialResponse, HttpStatusCode.BadRequest);
	}

	[Fact]
	public async Task GetUnitSummary_NonExistentUnit_ReturnsNotFound404()
	{
		using var adminClient = CreateClientForRole("Admin");
		using var response = await adminClient.GetAsync(
			$"/api/v1/reports/units/{Guid.NewGuid()}/summary?fromDate=2026-11-01&toDate=2026-11-30");

		await AssertProblemDetailsAsync(response, HttpStatusCode.NotFound);
	}

	[Theory]
	[InlineData("Member")]
	[InlineData("Professional")]
	public async Task GetUnitSummary_NonAdminRoles_ReturnForbidden403(string role)
	{
		var seeded = await SeedMultiUnitReportScenarioAsync();

		using var client = CreateClientForRole(role);
		using var response = await client.GetAsync(
			$"/api/v1/reports/units/{seeded.TargetUnitId}/summary?fromDate=2026-11-01&toDate=2026-11-30");

		await AssertProblemDetailsAsync(response, HttpStatusCode.Forbidden);
	}

	private async Task<SeededReportScenario> SeedMultiUnitReportScenarioAsync()
	{
		var targetUnit = new AcademyUnit($"RPT-{Guid.NewGuid():N}"[..10], "Unidade Relatorio", $"119998880001{Random.Shared.Next(10, 99)}");
		var otherUnit = new AcademyUnit($"OTH-{Guid.NewGuid():N}"[..10], "Outra Unidade", $"229998880001{Random.Shared.Next(10, 99)}");

		var plan = new Plan($"Plano Relatorio {Guid.NewGuid():N}", 199.90m, 0m, 6, 5);

		var member1 = CreateMember(targetUnit.Id, out var user1);
		var member2 = CreateMember(targetUnit.Id, out var user2);
		var member3 = CreateMember(targetUnit.Id, out var user3);
		var otherMember = CreateMember(otherUnit.Id, out var otherUser);

		// 1) Matrícula Ativa na targetUnit
		var activeEnrollment = new Enrollment(member1.Id, plan.Id, targetUnit.Id, new DateOnly(2026, 10, 1), new DateOnly(2027, 4, 1), 199.90m);

		// Parcela paga dentro do período (2026-11-10) -> entra em settledRevenue (249.90)
		var paidInPeriod = new Installment(activeEnrollment.Id, targetUnit.Id, 1, new DateOnly(2026, 11, 10), 249.90m);
		paidInPeriod.Settle(EPaymentMethod.CreditCard, new DateTime(2026, 11, 10, 14, 0, 0, DateTimeKind.Utc));

		// Parcela paga fora do período (2026-10-10) -> NÃO entra
		var paidOutOfPeriod = new Installment(activeEnrollment.Id, targetUnit.Id, 2, new DateOnly(2026, 10, 10), 500.00m);
		paidOutOfPeriod.Settle(EPaymentMethod.Pix, new DateTime(2026, 10, 10, 14, 0, 0, DateTimeKind.Utc));

		// Parcela pendente dentro do período (2026-11-25) -> entra em pendingRevenue (180.50)
		var pendingInPeriod = new Installment(activeEnrollment.Id, targetUnit.Id, 3, new DateOnly(2026, 11, 25), 180.50m);

		// Parcela vencida dentro do período (2026-11-05) -> entra em overdueRevenue (95.25)
		var overdueInPeriod = new Installment(activeEnrollment.Id, targetUnit.Id, 4, new DateOnly(2026, 11, 5), 95.25m);
		overdueInPeriod.MarkAsOverdue(new DateOnly(2026, 11, 6), new DateTime(2026, 11, 6, 12, 0, 0, DateTimeKind.Utc));

		// Parcela cancelada dentro do período -> NÃO entra
		var canceledInPeriod = new Installment(activeEnrollment.Id, targetUnit.Id, 5, new DateOnly(2026, 11, 15), 300.00m);
		canceledInPeriod.Cancel();

		activeEnrollment.Installments.AddRange([paidInPeriod, paidOutOfPeriod, pendingInPeriod, overdueInPeriod, canceledInPeriod]);

		// 2) Matrícula Trancada na targetUnit
		var frozenEnrollment = new Enrollment(member2.Id, plan.Id, targetUnit.Id, new DateOnly(2026, 10, 1), new DateOnly(2027, 4, 1), 199.90m);
		frozenEnrollment.Freeze(new DateOnly(2026, 11, 12));

		// 3) Matrícula Cancelada na targetUnit (não deve contar em active nem frozen)
		var canceledEnrollment = new Enrollment(member3.Id, plan.Id, targetUnit.Id, new DateOnly(2026, 10, 1), new DateOnly(2027, 4, 1), 199.90m);
		canceledEnrollment.Cancel();

		// 4) Matrícula e receitas na otherUnit (isolamento multi-unidade)
		var otherEnrollment = new Enrollment(otherMember.Id, plan.Id, otherUnit.Id, new DateOnly(2026, 10, 1), new DateOnly(2027, 4, 1), 199.90m);
		var otherPaid = new Installment(otherEnrollment.Id, otherUnit.Id, 1, new DateOnly(2026, 11, 10), 999.00m);
		otherPaid.Settle(EPaymentMethod.Pix, new DateTime(2026, 11, 10, 12, 0, 0, DateTimeKind.Utc));
		otherEnrollment.Installments.Add(otherPaid);

		// Check-ins: 2 na targetUnit dentro de novembro, 1 na targetUnit em outubro, 1 na otherUnit em novembro
		var checkIn1 = new UnitCheckIn(targetUnit.Id, member1.Id, activeEnrollment.Id, new DateTimeOffset(2026, 11, 3, 10, 0, 0, TimeSpan.Zero), new DateOnly(2026, 11, 3));
		var checkIn2 = new UnitCheckIn(targetUnit.Id, member1.Id, activeEnrollment.Id, new DateTimeOffset(2026, 11, 20, 10, 0, 0, TimeSpan.Zero), new DateOnly(2026, 11, 20));
		var checkInOutOfPeriod = new UnitCheckIn(targetUnit.Id, member1.Id, activeEnrollment.Id, new DateTimeOffset(2026, 10, 28, 10, 0, 0, TimeSpan.Zero), new DateOnly(2026, 10, 28));
		var checkInOtherUnit = new UnitCheckIn(otherUnit.Id, otherMember.Id, otherEnrollment.Id, new DateTimeOffset(2026, 11, 10, 10, 0, 0, TimeSpan.Zero), new DateOnly(2026, 11, 10));

		using var scope = factory.Services.CreateScope();
		var db = scope.ServiceProvider.GetRequiredService<AcademyDbContext>();
		db.Users.AddRange(user1, user2, user3, otherUser);
		db.AcademyUnits.AddRange(targetUnit, otherUnit);
		db.Members.AddRange(member1, member2, member3, otherMember);
		db.Plans.Add(plan);
		db.Enrollments.AddRange(activeEnrollment, frozenEnrollment, canceledEnrollment, otherEnrollment);
		db.UnitCheckIns.AddRange(checkIn1, checkIn2, checkInOutOfPeriod, checkInOtherUnit);
		await db.SaveChangesAsync();

		return new SeededReportScenario(targetUnit.Id, otherUnit.Id);
	}

	private static Member CreateMember(Guid homeUnitId, out ApplicationUser user)
	{
		var userId = Guid.CreateVersion7();
		user = new ApplicationUser
		{
			Id = userId,
			UserName = $"rpt-member-{userId:N}",
			NormalizedUserName = $"RPT-MEMBER-{userId:N}".ToUpperInvariant(),
			Email = $"rpt-{userId:N}@example.test",
			NormalizedEmail = $"RPT-{userId:N}@EXAMPLE.TEST".ToUpperInvariant(),
			FirstName = "Aluno",
			LastName = "Relatorio",
			EmailConfirmed = true,
			SecurityStamp = Guid.NewGuid().ToString("N")
		};
		var member = new Member(userId, $"Aluno {userId:N}"[..20], $"{Random.Shared.Next(100000000, 999999999)}{Random.Shared.Next(10, 99)}", new DateOnly(1993, 4, 15), homeUnitId: homeUnitId);
		member.SignParQ(DateTime.UtcNow);
		return member;
	}

	private HttpClient CreateClientForRole(string role, Guid? userId = null)
	{
		var client = factory.CreateClient();
		client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", CreateToken(role, userId));
		return client;
	}

	private static string CreateToken(string role, Guid? userId = null)
	{
		var claims = new Claim[]
		{
			new(JwtRegisteredClaimNames.Sub, (userId ?? Guid.NewGuid()).ToString()),
			new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
			new("role", role)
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

	private static async Task AssertProblemDetailsAsync(HttpResponseMessage response, HttpStatusCode expectedStatus)
	{
		Assert.Equal(expectedStatus, response.StatusCode);
		Assert.StartsWith("application/problem+json", response.Content.Headers.ContentType?.ToString(), StringComparison.OrdinalIgnoreCase);
		using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
		Assert.Equal((int)expectedStatus, document.RootElement.GetProperty("status").GetInt32());
		Assert.False(string.IsNullOrWhiteSpace(document.RootElement.GetProperty("title").GetString()));
		Assert.False(string.IsNullOrWhiteSpace(document.RootElement.GetProperty("instance").GetString()));
	}

	private sealed record SeededReportScenario(Guid TargetUnitId, Guid OtherUnitId);

	private sealed class RelationalReportsWebApplicationFactory : WebApplicationFactory<Program>
	{
		private readonly string connectionString;

		public RelationalReportsWebApplicationFactory(string connectionString)
		{
			this.connectionString = connectionString;
		}

		protected override void ConfigureWebHost(IWebHostBuilder builder)
		{
			builder.UseEnvironment("Testing");
			builder.UseSetting("ConnectionStrings:DefaultConnection", @"Server=(localdb)\mssqllocaldb;Database=TraininAppTests;Trusted_Connection=True;");
			builder.UseSetting("Jwt:Key", "test-signing-key-with-at-least-32-characters");
			builder.UseSetting("Jwt:Issuer", "TraininApp.API");
			builder.UseSetting("Jwt:Audience", "TraininApp.Client");
			builder.UseSetting("RateLimiting:Authenticated:PermitLimit", "100");
			builder.UseSetting("RateLimiting:Authenticated:WindowSeconds", "60");
			builder.ConfigureAppConfiguration((context, configuration) =>
			{
				configuration.AddInMemoryCollection(new Dictionary<string, string?>
				{
					["ConnectionStrings:DefaultConnection"] = @"Server=(localdb)\mssqllocaldb;Database=TraininAppTests;Trusted_Connection=True;",
					["Jwt:Key"] = "test-signing-key-with-at-least-32-characters",
					["Jwt:Issuer"] = "TraininApp.API",
					["Jwt:Audience"] = "TraininApp.Client",
					["Cors:AllowedOrigins:0"] = "http://localhost:5173",
					["RateLimiting:Authenticated:PermitLimit"] = "100",
					["RateLimiting:Authenticated:WindowSeconds"] = "60"
				});
			});
			builder.ConfigureServices(services =>
			{
				services.RemoveAll<IDbContextOptionsConfiguration<AcademyDbContext>>();
				services.RemoveAll<DbContextOptions<AcademyDbContext>>();
				services.AddScoped<DbConnection>(sp =>
				{
					var conn = new SqliteConnection(connectionString);
					conn.Open();
					using var cmd = conn.CreateCommand();
					cmd.CommandText = "PRAGMA foreign_keys = ON; PRAGMA busy_timeout = 5000;";
					cmd.ExecuteNonQuery();
					return conn;
				});
				services.AddDbContext<AcademyDbContext>((sp, options) =>
				{
					var conn = sp.GetRequiredService<DbConnection>();
					options
						.UseSqlite(conn)
						.ReplaceService<IModelCustomizer, SqliteRowVersionModelCustomizer>()
						.AddInterceptors(new SqliteRowVersionTestInterceptor())
						.ConfigureWarnings(w => w.Ignore(RelationalEventId.PendingModelChangesWarning));
				});
			});
		}
	}
}
