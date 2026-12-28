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
using TraininApp.Domain.Entities;
using TraininApp.Infrastructure.Persistence;
using Xunit;

namespace TraininApp.Tests.Integration;



public sealed class AdminOutboxDeadLetterTests : IAsyncLifetime
{
	private readonly string connectionString;
	private readonly SqliteConnection keeperConnection;
	private readonly RelationalOutboxWebApplicationFactory factory;

	public AdminOutboxDeadLetterTests()
	{
		connectionString = $"Data Source=file:outbox_dlq_{Guid.NewGuid():N}?mode=memory&cache=shared";
		keeperConnection = new SqliteConnection(connectionString);
		keeperConnection.Open();
		factory = new RelationalOutboxWebApplicationFactory(connectionString);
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
	public async Task GetDeadLetters_AsAdmin_ReturnsOnlyDeadLetteredMessagesPaginated()
	{
		var seeded = await SeedOutboxMessagesAsync();

		using var adminClient = CreateClientForRole("Admin");
		using var response = await adminClient.GetAsync("/api/v1/admin/outbox/dead-letters?page=1&pageSize=2");

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);

		using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
		var root = doc.RootElement;

		Assert.Equal(3, root.GetProperty("totalItems").GetInt32());
		Assert.Equal(1, root.GetProperty("page").GetInt32());
		Assert.Equal(2, root.GetProperty("pageSize").GetInt32());

		var items = root.GetProperty("items");
		Assert.Equal(2, items.GetArrayLength());

		Assert.Equal(seeded.DeadLetter3Id, items[0].GetProperty("id").GetGuid());
		Assert.Equal("HttpRequestException", items[0].GetProperty("lastError").GetString());
		Assert.Equal(5, items[0].GetProperty("attempts").GetInt32());

		Assert.Equal(seeded.DeadLetter2Id, items[1].GetProperty("id").GetGuid());

		using var page2Response = await adminClient.GetAsync("/api/v1/admin/outbox/dead-letters?page=2&pageSize=2");
		Assert.Equal(HttpStatusCode.OK, page2Response.StatusCode);

		using var page2Doc = JsonDocument.Parse(await page2Response.Content.ReadAsStringAsync());
		var page2Items = page2Doc.RootElement.GetProperty("items");
		Assert.Single(page2Items.EnumerateArray());
		Assert.Equal(seeded.DeadLetter1Id, page2Items[0].GetProperty("id").GetGuid());
	}

	[Fact]
	public async Task RequeueDeadLetter_ValidDeadLetterMessage_ResetsStateWritesTimelineAndBecomesEligibleForProcessor()
	{
		var seeded = await SeedOutboxMessagesAsync();

		using var adminClient = CreateClientForRole("Admin");
		using var response = await adminClient.PostAsync(
			$"/api/v1/admin/outbox/dead-letters/{seeded.DeadLetter1Id}/requeue",
			content: null);

		Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);

		var deadline = DateTime.UtcNow.AddSeconds(6);
		PaymentOutboxMessage? updated = null;
		while (DateTime.UtcNow < deadline)
		{
			using var pollScope = factory.Services.CreateScope();
			var pollDb = pollScope.ServiceProvider.GetRequiredService<AcademyDbContext>();
			updated = await pollDb.PaymentOutboxMessages.AsNoTracking()
				.SingleAsync(m => m.Id == seeded.DeadLetter1Id);

			if (updated.ProcessedAtUtc is not null)
				break;

			await Task.Delay(150);
		}

		Assert.NotNull(updated);
		Assert.Null(updated.DeadLetteredAtUtc);
		Assert.Null(updated.LastError);
		Assert.NotNull(updated.ProcessedAtUtc);

		using var verifyScope = factory.Services.CreateScope();
		var verifyDb = verifyScope.ServiceProvider.GetRequiredService<AcademyDbContext>();
		var timelineEntry = await verifyDb.TimelineEntries.AsNoTracking()
			.SingleOrDefaultAsync(t => t.MemberId == seeded.MemberId
				&& t.RelatedEntityId == seeded.DeadLetter1Id
				&& t.RelatedEntityType == "PaymentOutboxMessage");

		Assert.NotNull(timelineEntry);
	}

	[Fact]
	public async Task RequeueDeadLetter_ActiveOrProcessedMessage_ReturnsConflict409()
	{
		var seeded = await SeedOutboxMessagesAsync();

		using var adminClient = CreateClientForRole("Admin");
		using var activeResponse = await adminClient.PostAsync(
			$"/api/v1/admin/outbox/dead-letters/{seeded.ActiveMessageId}/requeue",
			content: null);
		await AssertProblemDetailsAsync(activeResponse, HttpStatusCode.Conflict);

		using var processedResponse = await adminClient.PostAsync(
			$"/api/v1/admin/outbox/dead-letters/{seeded.ProcessedMessageId}/requeue",
			content: null);
		await AssertProblemDetailsAsync(processedResponse, HttpStatusCode.Conflict);
	}

	[Fact]
	public async Task RequeueDeadLetter_NonExistentMessage_ReturnsNotFound404()
	{
		using var adminClient = CreateClientForRole("Admin");
		using var response = await adminClient.PostAsync(
			$"/api/v1/admin/outbox/dead-letters/{Guid.NewGuid()}/requeue",
			content: null);

		await AssertProblemDetailsAsync(response, HttpStatusCode.NotFound);
	}

	[Theory]
	[InlineData("Member")]
	[InlineData("Professional")]
	public async Task DeadLetterEndpoints_NonAdminRoles_ReturnForbidden403(string role)
	{
		var seeded = await SeedOutboxMessagesAsync();

		using var client = CreateClientForRole(role);
		using var listResponse = await client.GetAsync("/api/v1/admin/outbox/dead-letters");
		await AssertProblemDetailsAsync(listResponse, HttpStatusCode.Forbidden);

		using var requeueResponse = await client.PostAsync(
			$"/api/v1/admin/outbox/dead-letters/{seeded.DeadLetter1Id}/requeue",
			content: null);
		await AssertProblemDetailsAsync(requeueResponse, HttpStatusCode.Forbidden);
	}

	private async Task<SeededOutboxScenario> SeedOutboxMessagesAsync()
	{
		var unit = new AcademyUnit($"DLQ-{Guid.NewGuid():N}"[..10], "Unidade DLQ", $"778889990001{Random.Shared.Next(10, 99)}");
		var memberUserId = Guid.CreateVersion7();
		var memberUser = new ApplicationUser
		{
			Id = memberUserId,
			UserName = $"dlq-member-{memberUserId:N}",
			NormalizedUserName = $"DLQ-MEMBER-{memberUserId:N}".ToUpperInvariant(),
			Email = $"dlq-{memberUserId:N}@example.test",
			NormalizedEmail = $"DLQ-{memberUserId:N}@EXAMPLE.TEST".ToUpperInvariant(),
			FirstName = "Aluno",
			LastName = "DLQ",
			EmailConfirmed = true,
			SecurityStamp = Guid.NewGuid().ToString("N")
		};

		var member = new Member(memberUserId, $"Aluno DLQ {Guid.NewGuid():N}", $"DLQ-{Guid.NewGuid():N}"[..14], new DateOnly(1995, 5, 10), homeUnitId: unit.Id);
		member.SignParQ(DateTime.UtcNow);

		var plan = new Plan($"Plano DLQ {Guid.NewGuid():N}", 150m, 0m, 1, 5);
		var today = unit.GetLocalDate(DateTimeOffset.UtcNow);
		var enrollment = new Enrollment(member.Id, plan.Id, unit.Id, today.AddDays(-5), today.AddMonths(1), 150m);
		var installment = new Installment(enrollment.Id, unit.Id, 1, today.AddDays(5), 150m);
		enrollment.Installments.Add(installment);

		var baseUtc = DateTime.UtcNow.AddMinutes(-30);

		var dlq1 = new PaymentOutboxMessage(member.Id, installment.Id);
		for (var i = 0; i < 5; i++) dlq1.Claim(baseUtc.AddMinutes(i));
		dlq1.MarkDeadLettered("TimeoutException", baseUtc.AddMinutes(10));

		var dlq2 = new PaymentOutboxMessage(member.Id, installment.Id);
		for (var i = 0; i < 5; i++) dlq2.Claim(baseUtc.AddMinutes(i));
		dlq2.MarkDeadLettered("SocketException", baseUtc.AddMinutes(15));

		var dlq3 = new PaymentOutboxMessage(member.Id, installment.Id);
		for (var i = 0; i < 5; i++) dlq3.Claim(baseUtc.AddMinutes(i));
		dlq3.MarkDeadLettered("HttpRequestException", baseUtc.AddMinutes(20));

		var active = new PaymentOutboxMessage(member.Id, installment.Id);
		active.Claim(baseUtc);
		active.MarkFailed("TransientError", DateTime.UtcNow.AddMinutes(10));

		var processed = new PaymentOutboxMessage(member.Id, installment.Id);
		processed.Claim(baseUtc);
		processed.MarkProcessed(baseUtc.AddSeconds(5));

		using var scope = factory.Services.CreateScope();
		var db = scope.ServiceProvider.GetRequiredService<AcademyDbContext>();
		db.Users.Add(memberUser);
		db.AcademyUnits.Add(unit);
		db.Members.Add(member);
		db.Plans.Add(plan);
		db.Enrollments.Add(enrollment);
		db.PaymentOutboxMessages.AddRange(dlq1, dlq2, dlq3, active, processed);
		await db.SaveChangesAsync();

		return new SeededOutboxScenario(member.Id, dlq1.Id, dlq2.Id, dlq3.Id, active.Id, processed.Id);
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

	private sealed record SeededOutboxScenario(
		Guid MemberId,
		Guid DeadLetter1Id,
		Guid DeadLetter2Id,
		Guid DeadLetter3Id,
		Guid ActiveMessageId,
		Guid ProcessedMessageId);

	private sealed class RelationalOutboxWebApplicationFactory : WebApplicationFactory<Program>
	{
		private readonly string connectionString;

		public RelationalOutboxWebApplicationFactory(string connectionString)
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