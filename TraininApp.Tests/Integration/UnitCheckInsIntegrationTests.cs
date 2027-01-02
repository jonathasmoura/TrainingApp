using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.Tokens;
using System.Data.Common;
using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;
using TraininApp.Application.Interfaces;
using TraininApp.Domain.Entities;
using TraininApp.Domain.Enums;
using TraininApp.Infrastructure.Persistence;
using Xunit;

namespace TraininApp.Tests.Integration;

public sealed class UnitCheckInsIntegrationTests : IAsyncLifetime
{
	private static int _taxIdSequence;
	private readonly string connectionString;
	private readonly SqliteConnection keeperConnection;
	private readonly RelationalCheckInWebApplicationFactory factory;

	public UnitCheckInsIntegrationTests()
	{
		connectionString = $"Data Source=file:checkin_{Guid.NewGuid():N}?mode=memory&cache=shared";
		keeperConnection = new SqliteConnection(connectionString);
		keeperConnection.Open();
		factory = new RelationalCheckInWebApplicationFactory(connectionString);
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
	public async Task PostCheckIn_EligibleMember_PersistsCheckInAndTimelineAtomically()
	{
		var seeded = await SeedScenarioAsync(EPlanAccessScope.SingleUnit);

		using var memberClient = CreateClientForRole("Member", seeded.MemberUserId);
		var payload = JsonSerializer.Serialize(new { memberId = seeded.MemberId });

		using var response = await memberClient.PostAsync($"/api/v1/units/{seeded.HomeUnitId}/check-ins", Json(payload));

		Assert.Equal(HttpStatusCode.Created, response.StatusCode);

		using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
		var checkInId = doc.RootElement.GetProperty("id").GetGuid();
		Assert.NotEqual(Guid.Empty, checkInId);
		Assert.Equal(seeded.HomeUnitId, doc.RootElement.GetProperty("unitId").GetGuid());
		Assert.Equal(seeded.MemberId, doc.RootElement.GetProperty("memberId").GetGuid());

		using var scope = factory.Services.CreateScope();
		var db = scope.ServiceProvider.GetRequiredService<AcademyDbContext>();

		var persistedCheckIn = await db.UnitCheckIns.AsNoTracking().SingleOrDefaultAsync(c => c.Id == checkInId);
		Assert.NotNull(persistedCheckIn);
		Assert.Equal(seeded.EnrollmentId, persistedCheckIn.EnrollmentId);

		var timelineEntry = await db.TimelineEntries.AsNoTracking()
			.SingleOrDefaultAsync(t => t.MemberId == seeded.MemberId
				&& t.RelatedEntityId == checkInId
				&& t.RelatedEntityType == "UnitCheckIn");
		Assert.NotNull(timelineEntry);
	}

	[Fact]
	public async Task PostCheckIn_DuplicateCheckInSameUnitAndLocalDate_ReturnsConflict409WithoutSecondTimeline()
	{
		var seeded = await SeedScenarioAsync(EPlanAccessScope.SingleUnit);
		var payload = JsonSerializer.Serialize(new { memberId = seeded.MemberId });

		using var client1 = CreateClientForRole("Member", seeded.MemberUserId);
		using var firstResponse = await client1.PostAsync($"/api/v1/units/{seeded.HomeUnitId}/check-ins", Json(payload));
		Assert.Equal(HttpStatusCode.Created, firstResponse.StatusCode);

		using var client2 = CreateClientForRole("Member", seeded.MemberUserId);
		using var duplicateResponse = await client2.PostAsync($"/api/v1/units/{seeded.HomeUnitId}/check-ins", Json(payload));

		await AssertProblemDetailsAsync(duplicateResponse, HttpStatusCode.Conflict);

		using var scope = factory.Services.CreateScope();
		var db = scope.ServiceProvider.GetRequiredService<AcademyDbContext>();
		Assert.Equal(1, await db.UnitCheckIns.CountAsync(c => c.MemberId == seeded.MemberId && c.UnitId == seeded.HomeUnitId));
		Assert.Equal(1, await db.TimelineEntries.CountAsync(t => t.MemberId == seeded.MemberId && t.RelatedEntityType == "UnitCheckIn"));
	}

	[Fact]
	public async Task PostCheckIn_ConcurrentDuplicateRequests_OnlyOnePersistsAndNoPartialRecordsRemain()
	{
		var seeded = await SeedScenarioAsync(EPlanAccessScope.Network);
		var payload = JsonSerializer.Serialize(new { memberId = seeded.MemberId });

		using var clientA = CreateClientForRole("Admin");
		using var clientB = CreateClientForRole("Admin");

		var taskA = clientA.PostAsync($"/api/v1/units/{seeded.BranchUnitId}/check-ins", Json(payload));
		var taskB = clientB.PostAsync($"/api/v1/units/{seeded.BranchUnitId}/check-ins", Json(payload));

		var responses = await Task.WhenAll(taskA, taskB);
		try
		{
			var statuses = responses.Select(r => r.StatusCode).ToArray();
			Assert.Single(statuses, s => s == HttpStatusCode.Created);
			Assert.Single(statuses, s => s != HttpStatusCode.Created);

			using var scope = factory.Services.CreateScope();
			var db = scope.ServiceProvider.GetRequiredService<AcademyDbContext>();
			Assert.Equal(1, await db.UnitCheckIns.CountAsync(c => c.MemberId == seeded.MemberId && c.UnitId == seeded.BranchUnitId));
			Assert.Equal(1, await db.TimelineEntries.CountAsync(t => t.MemberId == seeded.MemberId && t.RelatedEntityType == "UnitCheckIn"));
		}
		finally
		{
			foreach (var r in responses)
				r.Dispose();
		}
	}

	[Fact]
	public async Task PostCheckIn_SingleUnitPlanAtBranchUnit_ReturnsUnprocessableEntity422()
	{
		var seeded = await SeedScenarioAsync(EPlanAccessScope.SingleUnit);
		var payload = JsonSerializer.Serialize(new { memberId = seeded.MemberId });

		using var memberClient = CreateClientForRole("Member", seeded.MemberUserId);
		using var response = await memberClient.PostAsync($"/api/v1/units/{seeded.BranchUnitId}/check-ins", Json(payload));

		await AssertProblemDetailsAsync(response, HttpStatusCode.UnprocessableEntity);
	}

	[Fact]
	public async Task PostCheckIn_NetworkPlanAtBranchUnit_ReturnsCreated201()
	{
		var seeded = await SeedScenarioAsync(EPlanAccessScope.Network);
		var payload = JsonSerializer.Serialize(new { memberId = seeded.MemberId });

		using var memberClient = CreateClientForRole("Member", seeded.MemberUserId);
		using var response = await memberClient.PostAsync($"/api/v1/units/{seeded.BranchUnitId}/check-ins", Json(payload));

		Assert.Equal(HttpStatusCode.Created, response.StatusCode);
	}

	[Fact]
	public async Task PostCheckIn_OverdueInstallment_ReturnsUnprocessableEntity422()
	{
		var seeded = await SeedScenarioAsync(EPlanAccessScope.Network, overdueInstallment: true);
		var payload = JsonSerializer.Serialize(new { memberId = seeded.MemberId });

		using var memberClient = CreateClientForRole("Member", seeded.MemberUserId);
		using var response = await memberClient.PostAsync($"/api/v1/units/{seeded.HomeUnitId}/check-ins", Json(payload));

		await AssertProblemDetailsAsync(response, HttpStatusCode.UnprocessableEntity);
	}

	[Fact]
	public async Task PostCheckIn_MemberTryingToCheckInAnotherMember_ReturnsForbidden403()
	{
		var victim = await SeedScenarioAsync(EPlanAccessScope.Network);
		var attacker = await SeedScenarioAsync(EPlanAccessScope.Network);
		var payload = JsonSerializer.Serialize(new { memberId = victim.MemberId });

		using var attackerClient = CreateClientForRole("Member", attacker.MemberUserId);
		using var response = await attackerClient.PostAsync($"/api/v1/units/{victim.HomeUnitId}/check-ins", Json(payload));

		await AssertProblemDetailsAsync(response, HttpStatusCode.Forbidden);
	}

	[Fact]
	public async Task PostCheckIn_ProfessionalRegisteringForMember_ReturnsCreated201()
	{
		var seeded = await SeedScenarioAsync(EPlanAccessScope.SingleUnit);
		var payload = JsonSerializer.Serialize(new { memberId = seeded.MemberId });

		using var professionalClient = CreateClientForRole("Professional");
		using var response = await professionalClient.PostAsync($"/api/v1/units/{seeded.HomeUnitId}/check-ins", Json(payload));

		Assert.Equal(HttpStatusCode.Created, response.StatusCode);
	}

	[Fact]
	public async Task PostCheckIn_NonExistentUnit_ReturnsNotFound404()
	{
		var seeded = await SeedScenarioAsync(EPlanAccessScope.Network);
		var payload = JsonSerializer.Serialize(new { memberId = seeded.MemberId });

		using var adminClient = CreateClientForRole("Admin");
		using var response = await adminClient.PostAsync($"/api/v1/units/{Guid.NewGuid()}/check-ins", Json(payload));

		await AssertProblemDetailsAsync(response, HttpStatusCode.NotFound);
	}

	private static string NextUniqueTaxId()
	{
		var seq = Interlocked.Increment(ref _taxIdSequence);
		return $"{seq:D8}000191";
	}

	private async Task<SeededCheckInScenario> SeedScenarioAsync(EPlanAccessScope scope, bool overdueInstallment = false)
	{
		var homeUnit = new AcademyUnit($"HQ-{Guid.NewGuid():N}"[..10], "Unidade Matriz", NextUniqueTaxId());
		var branchUnit = new AcademyUnit($"BR-{Guid.NewGuid():N}"[..10], "Unidade Filial", NextUniqueTaxId());

		var memberUserId = Guid.CreateVersion7();
		var memberUser = new ApplicationUser
		{
			Id = memberUserId,
			UserName = $"checkin-member-{memberUserId:N}",
			NormalizedUserName = $"CHECKIN-MEMBER-{memberUserId:N}".ToUpperInvariant(),
			Email = $"checkin-{memberUserId:N}@example.test",
			NormalizedEmail = $"CHECKIN-{memberUserId:N}@EXAMPLE.TEST".ToUpperInvariant(),
			FirstName = "Aluno",
			LastName = "CheckIn",
			EmailConfirmed = true,
			SecurityStamp = Guid.NewGuid().ToString("N")
		};

		var member = new Member(memberUserId, $"Aluno CheckIn {Guid.NewGuid():N}", $"CHK-{Guid.NewGuid():N}"[..14], new DateOnly(1992, 8, 20), homeUnitId: homeUnit.Id);
		member.SignParQ(DateTime.UtcNow);

		var plan = new Plan($"Plano {scope} {Guid.NewGuid():N}", monthlyBaseAmount: 190m, enrollmentFee: 0m, durationMonths: 3, daysPerWeek: 5, accessScope: scope);
		var todayLocal = homeUnit.GetLocalDate(DateTimeOffset.UtcNow);
		var enrollment = new Enrollment(member.Id, plan.Id, homeUnit.Id, todayLocal.AddDays(-10), todayLocal.AddMonths(2), plan.MonthlyBaseAmount);

		var dueDate = overdueInstallment ? todayLocal.AddDays(-2) : todayLocal.AddDays(10);
		enrollment.Installments.Add(new Installment(enrollment.Id, homeUnit.Id, 1, dueDate, 190m));

		using var serviceScope = factory.Services.CreateScope();
		var db = serviceScope.ServiceProvider.GetRequiredService<AcademyDbContext>();
		db.Users.Add(memberUser);
		db.AcademyUnits.AddRange(homeUnit, branchUnit);
		db.Members.Add(member);
		db.Plans.Add(plan);
		db.Enrollments.Add(enrollment);
		await db.SaveChangesAsync();

		return new SeededCheckInScenario(homeUnit.Id, branchUnit.Id, memberUserId, member.Id, enrollment.Id);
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

	private sealed record SeededCheckInScenario(
		Guid HomeUnitId,
		Guid BranchUnitId,
		Guid MemberUserId,
		Guid MemberId,
		Guid EnrollmentId);

	private sealed class FailingTimelineService : ITimelineService
	{
		public Task AddMemberCreatedAsync(Guid memberId, CancellationToken cancellationToken) => Task.CompletedTask;
		public Task AddProfessionalCreatedAsync(Guid professionalId, CancellationToken cancellationToken) => Task.CompletedTask;
		public Task AddEnrollmentCreatedAsync(Guid memberId, Guid enrollmentId, CancellationToken cancellationToken) => Task.CompletedTask;
		public Task AddEnrollmentUpdatedAsync(Guid memberId, Guid enrollmentId, CancellationToken cancellationToken) => Task.CompletedTask;
		public Task AddEnrollmentCancelledAsync(Guid memberId, Guid enrollmentId, CancellationToken cancellationToken) => Task.CompletedTask;
		public Task AddWorkoutPlanCreatedAsync(Guid memberId, Guid professionalId, Guid workoutPlanId, CancellationToken cancellationToken) => Task.CompletedTask;
		public Task AddWorkoutPlanUpdatedAsync(Guid memberId, Guid professionalId, Guid workoutPlanId, CancellationToken cancellationToken) => Task.CompletedTask;
		public Task AddInstallmentPaidAsync(Guid memberId, Guid installmentId, CancellationToken cancellationToken) => Task.CompletedTask;
		public Task AddUnitCheckInRegisteredAsync(Guid memberId, Guid unitId, Guid checkInId, CancellationToken cancellationToken)
			=> throw new InvalidOperationException("Simulated timeline persistence failure.");

		public Task<PagedResult<TimelineEntryDto>> GetMemberTimelineAsync(Guid memberId, DateTime? fromUtc, DateTime? toUtc, string? eventType, int page, int pageSize, CancellationToken cancellationToken)
			=> throw new NotSupportedException();

		public Task<PagedResult<TimelineEntryDto>> GetProfessionalTimelineAsync(Guid professionalId, DateTime? fromUtc, DateTime? toUtc, string? eventType, int page, int pageSize, CancellationToken cancellationToken)
			=> throw new NotSupportedException();

		public Task AddEnrollmentClosedAsync(Guid memberId, Guid enrollmentId, CancellationToken cancellationToken)
			=> Task.CompletedTask;

		public Task AddParQRenewedAsync(Guid memberId, Guid memberUserId, Guid? performedByUserId, CancellationToken cancellationToken)
			=> Task.CompletedTask;

		public Task AddAcademyUnitCreatedAsync(Guid unitId, Guid? performedByUserId, CancellationToken cancellationToken) => Task.CompletedTask;
		public Task AddAcademyUnitUpdatedAsync(Guid unitId, Guid? performedByUserId, CancellationToken cancellationToken) => Task.CompletedTask;
		public Task AddAcademyUnitActivatedAsync(Guid unitId, Guid? performedByUserId, CancellationToken cancellationToken) => Task.CompletedTask;
		public Task AddAcademyUnitDeactivatedAsync(Guid unitId, Guid? performedByUserId, CancellationToken cancellationToken) => Task.CompletedTask;
		public Task AddMemberHomeUnitTransferredAsync(Guid memberId, Guid fromUnitId, Guid toUnitId, Guid? performedByUserId, CancellationToken cancellationToken) => Task.CompletedTask;
	}

	internal sealed class RelationalCheckInWebApplicationFactory(string connectionString) : WebApplicationFactory<Program>
	{
		protected override void ConfigureWebHost(IWebHostBuilder builder)
		{
			builder.UseEnvironment("Testing");
			builder.UseSetting("ConnectionStrings:DefaultConnection", "Server=(localdb)\\mssqllocaldb;Database=TraininAppTests;Trusted_Connection=True;");
			builder.UseSetting("Jwt:Key", "test-signing-key-with-at-least-32-characters");
			builder.UseSetting("Jwt:Issuer", "TraininApp.API");
			builder.UseSetting("Jwt:Audience", "TraininApp.Client");
			builder.UseSetting("RateLimiting:Authenticated:PermitLimit", "100");
			builder.UseSetting("RateLimiting:Authenticated:WindowSeconds", "60");
			builder.ConfigureAppConfiguration((_, configuration) =>
			{
				configuration.AddInMemoryCollection(new Dictionary<string, string?>
				{
					["ConnectionStrings:DefaultConnection"] = "Server=(localdb)\\mssqllocaldb;Database=TraininAppTests;Trusted_Connection=True;",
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
				services.AddScoped<DbConnection>(_ =>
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

	[Fact]
	public async Task PostCheckIn_ConcurrentDuplicateRequests_OnlyOneSucceedsAndSecondReturnsConflict409()
	{
		var seeded = await SeedScenarioAsync(EPlanAccessScope.Network);
		var payload = JsonSerializer.Serialize(new { memberId = seeded.MemberId });

		using var clientA = CreateClientForRole("Admin");
		using var clientB = CreateClientForRole("Admin");

		var taskA = clientA.PostAsync($"/api/v1/units/{seeded.BranchUnitId}/check-ins", Json(payload));
		var taskB = clientB.PostAsync($"/api/v1/units/{seeded.BranchUnitId}/check-ins", Json(payload));

		var responses = await Task.WhenAll(taskA, taskB);
		try
		{
			var ordered = responses.OrderBy(r => (int)r.StatusCode).ToArray();
			Assert.Equal(HttpStatusCode.Created, ordered[0].StatusCode);
			await AssertProblemDetailsAsync(ordered[1], HttpStatusCode.Conflict);

			using var scope = factory.Services.CreateScope();
			var db = scope.ServiceProvider.GetRequiredService<AcademyDbContext>();
			Assert.Equal(1, await db.UnitCheckIns.CountAsync(c => c.MemberId == seeded.MemberId && c.UnitId == seeded.BranchUnitId));
			Assert.Equal(1, await db.TimelineEntries.CountAsync(t => t.MemberId == seeded.MemberId && t.RelatedEntityType == "UnitCheckIn"));
		}
		finally
		{
			foreach (var r in responses)
				r.Dispose();
		}
	}

	[Fact]
	public async Task GetUnitCheckIns_EnforcesAuthorizationAndIsolatesByUnit()
	{
		var seeded = await SeedScenarioAsync(EPlanAccessScope.Network);
		var payload = JsonSerializer.Serialize(new { memberId = seeded.MemberId });

		using var adminClient = CreateClientForRole("Admin");
		using var createHome = await adminClient.PostAsync($"/api/v1/units/{seeded.HomeUnitId}/check-ins", Json(payload));
		Assert.Equal(HttpStatusCode.Created, createHome.StatusCode);
		using var homeDoc = JsonDocument.Parse(await createHome.Content.ReadAsStringAsync());
		var homeCheckInId = homeDoc.RootElement.GetProperty("id").GetGuid();

		using var createBranch = await adminClient.PostAsync($"/api/v1/units/{seeded.BranchUnitId}/check-ins", Json(payload));
		Assert.Equal(HttpStatusCode.Created, createBranch.StatusCode);
		using var branchDoc = JsonDocument.Parse(await createBranch.Content.ReadAsStringAsync());
		var branchCheckInId = branchDoc.RootElement.GetProperty("id").GetGuid();

		using var memberClient = CreateClientForRole("Member", seeded.MemberUserId);
		using var forbiddenList = await memberClient.GetAsync($"/api/v1/units/{seeded.HomeUnitId}/check-ins?page=1&pageSize=10");
		await AssertProblemDetailsAsync(forbiddenList, HttpStatusCode.Forbidden);

		using var adminList = await adminClient.GetAsync($"/api/v1/units/{seeded.HomeUnitId}/check-ins?page=1&pageSize=10");
		Assert.Equal(HttpStatusCode.OK, adminList.StatusCode);

		using var doc = JsonDocument.Parse(await adminList.Content.ReadAsStringAsync());
		Assert.Equal(1, doc.RootElement.GetProperty("totalItems").GetInt32());

		var items = doc.RootElement.GetProperty("items").EnumerateArray().ToList();
		var returnedItem = Assert.Single(items);
		Assert.Equal(homeCheckInId, returnedItem.GetProperty("id").GetGuid());
		Assert.Equal(seeded.HomeUnitId, returnedItem.GetProperty("unitId").GetGuid());
		Assert.DoesNotContain(items, item => item.GetProperty("id").GetGuid() == branchCheckInId);
	}

	[Fact]
	public async Task PostCheckIn_WhenTimelinePersistenceFails_RollsBackCheckInAtomically()
	{
		var seeded = await SeedScenarioAsync(EPlanAccessScope.SingleUnit);
		var payload = JsonSerializer.Serialize(new { memberId = seeded.MemberId });

		using var failingFactory = factory.WithWebHostBuilder(builder =>
		{
			builder.ConfigureServices(services =>
			{
				services.RemoveAll<ITimelineService>();
				services.AddScoped<ITimelineService, FailingTimelineService>();
			});
		});

		using var client = failingFactory.CreateClient();
		client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", CreateToken("Admin"));

		using var response = await client.PostAsync($"/api/v1/units/{seeded.HomeUnitId}/check-ins", Json(payload));
		Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);

		using var scope = factory.Services.CreateScope();
		var db = scope.ServiceProvider.GetRequiredService<AcademyDbContext>();
		Assert.Equal(0, await db.UnitCheckIns.CountAsync(c => c.MemberId == seeded.MemberId));
		Assert.Equal(0, await db.TimelineEntries.CountAsync(t => t.MemberId == seeded.MemberId));
	}
}

