using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;
using System.Net;
using System.Text.Json;
using TraininApp.Infrastructure.Persistence;
using Xunit;

namespace TraininApp.Tests.Integration;

public sealed class HealthChecksIntegrationTests : IAsyncLifetime
{
	private readonly string connectionString;
	private readonly SqliteConnection keeperConnection;
	private readonly UnitCheckInsIntegrationTests.RelationalCheckInWebApplicationFactory factory;

	public HealthChecksIntegrationTests()
	{
		connectionString = $"Data Source=file:health_{Guid.NewGuid():N}?mode=memory&cache=shared";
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
	public async Task GetHealthLive_Returns200Healthy_WithoutAuthentication()
	{
		using var client = factory.CreateClient();
		using var response = await client.GetAsync("/health/live");

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		var body = await response.Content.ReadAsStringAsync();

		using var doc = JsonDocument.Parse(body);
		Assert.Equal("Healthy", doc.RootElement.GetProperty("status").GetString());
		Assert.DoesNotContain("Server=", body, StringComparison.OrdinalIgnoreCase);
		Assert.DoesNotContain("Data Source=", body, StringComparison.OrdinalIgnoreCase);
	}

	[Fact]
	public async Task GetHealthReady_WithFreshPendingMessages_Remains200Healthy()
	{
		using (var scope = factory.Services.CreateScope())
		{
			var db = scope.ServiceProvider.GetRequiredService<AcademyDbContext>();
			db.PaymentOutboxMessages.Add(new PaymentOutboxMessage(Guid.CreateVersion7(), Guid.CreateVersion7()));
			await db.SaveChangesAsync();
		}

		using var client = factory.CreateClient();
		using var response = await client.GetAsync("/health/ready");

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
		Assert.Equal("Healthy", doc.RootElement.GetProperty("status").GetString());
	}

	[Fact]
	public async Task GetHealthReady_WithDeadLetterMessage_Returns200Degraded()
	{
		using (var scope = factory.Services.CreateScope())
		{
			var db = scope.ServiceProvider.GetRequiredService<AcademyDbContext>();
			var msg = new PaymentOutboxMessage(Guid.CreateVersion7(), Guid.CreateVersion7());
			msg.MarkDeadLettered("Gateway timeout", DateTime.UtcNow);
			db.PaymentOutboxMessages.Add(msg);
			await db.SaveChangesAsync();
		}

		using var client = factory.CreateClient();
		using var response = await client.GetAsync("/health/ready");

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
		Assert.Equal("Degraded", doc.RootElement.GetProperty("status").GetString());
	}

	[Fact]
	public async Task GetHealthReady_WithStalePendingBacklogAboveThreshold_Returns503Unhealthy()
	{
		var fakeTime = new FakeTimeProvider(DateTimeOffset.UtcNow);

		using var agedFactory = factory.WithWebHostBuilder(builder =>
		{
			builder.ConfigureServices(services =>
			{
				// Impede que o worker em background drene a fila antes da sonda HTTP validar o represamento
				services.RemoveAll<Microsoft.Extensions.Hosting.IHostedService>();
				services.RemoveAll<TimeProvider>();
				services.AddSingleton<TimeProvider>(fakeTime);
			});
		});

		using (var scope = agedFactory.Services.CreateScope())
		{
			var db = scope.ServiceProvider.GetRequiredService<AcademyDbContext>();
			for (var i = 0; i < 51; i++)
			{
				db.PaymentOutboxMessages.Add(new PaymentOutboxMessage(Guid.CreateVersion7(), Guid.CreateVersion7()));
			}
			await db.SaveChangesAsync();
		}

		// Avança o relógio em 15 minutos (> MaxPendingAgeMinutes = 10)
		fakeTime.Advance(TimeSpan.FromMinutes(15));

		using var client = agedFactory.CreateClient();
		using var response = await client.GetAsync("/health/ready");

		Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
		var body = await response.Content.ReadAsStringAsync();

		using var doc = JsonDocument.Parse(body);
		Assert.Equal("Unhealthy", doc.RootElement.GetProperty("status").GetString());
		Assert.DoesNotContain("Data Source=", body, StringComparison.OrdinalIgnoreCase);
	}

	[Fact]
	public async Task GetHealthReady_WhenDatabaseFails_Returns503Sanitized_WhileLiveStays200()
	{
		var failReads = false;

		using var brokenDbFactory = factory.WithWebHostBuilder(builder =>
		{
			builder.ConfigureServices(services =>
			{
				services.RemoveAll<Microsoft.EntityFrameworkCore.Infrastructure.IDbContextOptionsConfiguration<AcademyDbContext>>();
				services.RemoveAll<DbContextOptions<AcademyDbContext>>();
				services.RemoveAll<System.Data.Common.DbConnection>();
				services.AddScoped<System.Data.Common.DbConnection>(_ =>
				{
					if (failReads)
						return new SqliteConnection("Data Source=Z:\\nonexistent_secret_folder\\SecretDbName.db;Mode=ReadOnly");

					var conn = new SqliteConnection(connectionString);
					conn.Open();
					return conn;
				});
				services.AddDbContext<AcademyDbContext>((sp, options) =>
				{
					var conn = sp.GetRequiredService<System.Data.Common.DbConnection>();
					options.UseSqlite(conn);
				});
			});
		});

		// Inicializa o cliente para concluir o DatabaseSeeder do startup com sucesso
		using var client = brokenDbFactory.CreateClient();

		// Simula queda do banco de dados após a inicialização da aplicação
		failReads = true;

		// /health/live não é acoplado ao SQL e permanece 200 Healthy
		using var liveResponse = await client.GetAsync("/health/live");
		Assert.Equal(HttpStatusCode.OK, liveResponse.StatusCode);

		// /health/ready retorna 503 sem vazar connection string, senha ou stack trace
		using var readyResponse = await client.GetAsync("/health/ready");
		Assert.Equal(HttpStatusCode.ServiceUnavailable, readyResponse.StatusCode);

		var body = await readyResponse.Content.ReadAsStringAsync();
		Assert.DoesNotContain("SecretDbName", body, StringComparison.Ordinal);
		Assert.DoesNotContain("nonexistent_secret_folder", body, StringComparison.Ordinal);
		Assert.DoesNotContain("Exception", body, StringComparison.Ordinal);
	}
}