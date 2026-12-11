using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using TraininApp.Infrastructure.Persistence;

namespace TraininApp.Tests.Integration;

public sealed class CustomWebApplicationFactory : WebApplicationFactory<Program>
{
	private readonly string databaseName = $"TraininAppTests-{Guid.NewGuid():N}";

	protected override void ConfigureWebHost(IWebHostBuilder builder)
	{
		builder.UseEnvironment("Testing");
		builder.UseSetting("ConnectionStrings:DefaultConnection", "Server=(localdb)\\mssqllocaldb;Database=TraininAppTests;Trusted_Connection=True;");
		builder.UseSetting("Jwt:Key", "test-signing-key-with-at-least-32-characters");
		builder.UseSetting("Jwt:Issuer", "TraininApp.API");
		builder.UseSetting("Jwt:Audience", "TraininApp.Client");
		builder.UseSetting("RateLimiting:Authenticated:PermitLimit", "2");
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
				["RateLimiting:Authenticated:PermitLimit"] = "2",
				["RateLimiting:Authenticated:WindowSeconds"] = "60"
			});
		});
		builder.ConfigureServices(services =>
		{
			services.RemoveAll<IDbContextOptionsConfiguration<AcademyDbContext>>();
			services.RemoveAll<DbContextOptions<AcademyDbContext>>();
			services.AddDbContext<AcademyDbContext>(options => options.UseInMemoryDatabase(databaseName));
		});
	}
}
