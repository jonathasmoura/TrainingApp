using System.Data.Common;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using TraininApp.Infrastructure.Persistence;

namespace TraininApp.Tests.Integration;

public sealed class ProductionHardeningWebApplicationFactory(string connectionString) : WebApplicationFactory<Program>
{
	protected override void ConfigureWebHost(IWebHostBuilder builder)
	{
		builder.UseEnvironment("Production");
		builder.UseSetting("ConnectionStrings:DefaultConnection", "Server=(localdb)\\mssqllocaldb;Database=TraininAppTests;Trusted_Connection=True;");
		builder.UseSetting("Jwt:Key", "test-signing-key-with-at-least-32-characters");
		builder.UseSetting("Jwt:Issuer", "TraininApp.API");
		builder.UseSetting("Jwt:Audience", "TraininApp.Client");
		builder.UseSetting("RateLimiting:Authentication:LoginPermitLimit", "2");
		builder.UseSetting("RateLimiting:Authentication:WindowSeconds", "60");
		builder.ConfigureAppConfiguration((_, configuration) =>
		{
			configuration.AddInMemoryCollection(new Dictionary<string, string?>
			{
				["ConnectionStrings:DefaultConnection"] = "Server=(localdb)\\mssqllocaldb;Database=TraininAppTests;Trusted_Connection=True;",
				["Jwt:Key"] = "test-signing-key-with-at-least-32-characters",
				["Jwt:Issuer"] = "TraininApp.API",
				["Jwt:Audience"] = "TraininApp.Client",
				["Cors:AllowedOrigins:0"] = "https://traininapp.test",
				["RateLimiting:Authentication:LoginPermitLimit"] = "2",
				["RateLimiting:Authentication:WindowSeconds"] = "60"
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
					.AddInterceptors(new SqliteRowVersionTestInterceptor());
			});
		});
	}
}