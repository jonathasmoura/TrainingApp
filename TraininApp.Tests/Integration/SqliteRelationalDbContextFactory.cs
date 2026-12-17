using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using TraininApp.Infrastructure.Persistence;

namespace TraininApp.Tests.Integration;


public sealed class SqliteRelationalDbContextFactory : IAsyncDisposable
{
	private readonly SqliteConnection _connection;
	public DbContextOptions<AcademyDbContext> Options { get; }

	private SqliteRelationalDbContextFactory(SqliteConnection connection, DbContextOptions<AcademyDbContext> options)
	{
		_connection = connection;
		Options = options;
	}

	public static async Task<SqliteRelationalDbContextFactory> CreateAsync()
	{
		var connection = new SqliteConnection("DataSource=:memory:");
		await connection.OpenAsync();

		var options = new DbContextOptionsBuilder<AcademyDbContext>()
			.UseSqlite(connection)
			.ReplaceService<IModelCustomizer, SqliteRowVersionModelCustomizer>()
			.AddInterceptors(new SqliteRowVersionTestInterceptor())
			.Options;

		await using var db = new AcademyDbContext(options);
		await db.Database.EnsureCreatedAsync();

		return new SqliteRelationalDbContextFactory(connection, options);
	}

	public AcademyDbContext CreateContext() => new(Options);

	public async ValueTask DisposeAsync()
	{
		await _connection.DisposeAsync();
	}
}