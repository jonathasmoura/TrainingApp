using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.Tokens;
using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using TraininApp.Application.Abstractions;
using TraininApp.Application.Exceptions;
using TraininApp.Domain.Entities;
using TraininApp.Infrastructure.Persistence;
using Xunit;

namespace TraininApp.Tests.Integration;

public sealed class ProductionHardeningTests : IAsyncLifetime
{
	private readonly string connectionString;
	private readonly SqliteConnection keeperConnection;
	private readonly ProductionHardeningWebApplicationFactory factory;

	public ProductionHardeningTests()
	{
		connectionString = $"Data Source=file:hardening_{Guid.NewGuid():N}?mode=memory&cache=shared";
		keeperConnection = new SqliteConnection(connectionString);
		keeperConnection.Open();
		factory = new ProductionHardeningWebApplicationFactory(connectionString);
	}

	public Task InitializeAsync() => Task.CompletedTask;

	public async Task DisposeAsync()
	{
		await factory.DisposeAsync();
		await keeperConnection.DisposeAsync();
	}

	[Fact]
	public async Task GlobalExceptionHandler_ConcurrencyConflictException_Returns409WithConcurrencyConflictTitle()
	{
		using var concurrencyFactory = factory.WithWebHostBuilder(builder =>
		{
			builder.ConfigureServices(services =>
			{
				services.RemoveAll<IDispatcher>();
				services.AddScoped<IDispatcher, ConcurrencyThrowingDispatcher>();
			});
		});

		using var client = concurrencyFactory.CreateClient();
		client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", CreateAdminToken());

		using var response = await client.GetAsync("/api/v1/members?page=1&pageSize=10");

		Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
		Assert.StartsWith("application/problem+json", response.Content.Headers.ContentType?.ToString(), StringComparison.OrdinalIgnoreCase);

		using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
		Assert.Equal(409, document.RootElement.GetProperty("status").GetInt32());
		Assert.Equal("concurrency_conflict", document.RootElement.GetProperty("title").GetString());
	}

	[Fact]
	public async Task ReverseProxy_ForwardedHeaders_IsolatesLoginRateLimitByClientIpAndPreservesHttps()
	{
		using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
		{
			AllowAutoRedirect = false
		});

		var loginPayload = JsonSerializer.Serialize(new
		{
			email = "nobody@traininapp.test",
			password = "WrongPassword123!"
		});

		for (var attempt = 0; attempt < 2; attempt++)
		{
			using var req = CreateProxiedLoginRequest(loginPayload, "203.0.113.10");
			using var res = await client.SendAsync(req);
			Assert.NotEqual(HttpStatusCode.MovedPermanently, res.StatusCode);
			Assert.NotEqual(HttpStatusCode.PermanentRedirect, res.StatusCode);
			Assert.NotEqual(HttpStatusCode.TooManyRequests, res.StatusCode);
		}

		using (var blockedReq = CreateProxiedLoginRequest(loginPayload, "203.0.113.10"))
		using (var blockedRes = await client.SendAsync(blockedReq))
		{
			Assert.Equal(HttpStatusCode.TooManyRequests, blockedRes.StatusCode);
		}

		using (var otherIpReq = CreateProxiedLoginRequest(loginPayload, "198.51.100.42"))
		using (var otherIpRes = await client.SendAsync(otherIpReq))
		{
			Assert.NotEqual(HttpStatusCode.TooManyRequests, otherIpRes.StatusCode);
		}
	}

	[Fact]
	public async Task StartupSeeder_InProductionEnvironment_SeedsDefaultHeadquartersPlansAndExercisesIdempotently()
	{
		using var scope = factory.Services.CreateScope();
		var db = scope.ServiceProvider.GetRequiredService<AcademyDbContext>();

		var hq = await db.AcademyUnits.FindAsync(AcademyUnit.DefaultHeadquartersId);
		Assert.NotNull(hq);
		Assert.Equal("HQ-001", hq.Code);
		Assert.True(await db.Plans.CountAsync(CancellationToken.None) >= 3);
		Assert.True(await db.Exercises.CountAsync(CancellationToken.None) >= 3);
	}

	private static HttpRequestMessage CreateProxiedLoginRequest(string jsonPayload, string clientIp)
	{
		var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/login")
		{
			Content = new StringContent(jsonPayload, Encoding.UTF8, "application/json")
		};
		request.Headers.Add("X-Forwarded-For", clientIp);
		request.Headers.Add("X-Forwarded-Proto", "https");
		return request;
	}

	private static string CreateAdminToken()
	{
		var claims = new Claim[]
		{
			new(JwtRegisteredClaimNames.Sub, Guid.NewGuid().ToString()),
			new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
			new("role", "Admin")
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

	private sealed class ConcurrencyThrowingDispatcher : IDispatcher
	{
		public Task<TResponse> Send<TResponse>(ICommand<TResponse> command, CancellationToken cancellationToken = default)
			=> throw new ConcurrencyConflictException("Simulated optimistic concurrency conflict.");

		public Task<TResponse> Query<TResponse>(IQuery<TResponse> query, CancellationToken cancellationToken = default)
			=> throw new ConcurrencyConflictException("Simulated optimistic concurrency conflict.");
	}
}