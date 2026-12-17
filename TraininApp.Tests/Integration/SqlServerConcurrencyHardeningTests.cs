using Microsoft.Data.SqlClient;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using TraininApp.Application.Common;
using TraininApp.Domain.Entities;
using TraininApp.Domain.Enums;
using TraininApp.Domain.Services;
using TraininApp.Infrastructure.Persistence;
using TraininApp.Infrastructure.Services;
using Xunit;

namespace TraininApp.Tests.Integration;

public sealed class SqlServerConcurrencyHardeningTests
{
	private static string GetConnectionString() =>
		Environment.GetEnvironmentVariable("TRAININAPP_SQLSERVER_TEST_CONNECTION")
		?? "Server=(localdb)\\mssqllocaldb;Database=TraininApp_ConcurrencyTests;Trusted_Connection=True;TrustServerCertificate=True;";

	private static async Task<bool> IsSqlServerAvailableAsync(string connectionString)
	{
		try
		{
			var builder = new SqlConnectionStringBuilder(connectionString)
			{
				InitialCatalog = "master",
				ConnectTimeout = 2
			};
			await using var conn = new SqlConnection(builder.ConnectionString);
			await conn.OpenAsync();
			return true;
		}
		catch
		{
			return false;
		}
	}

	[Fact]
	public async Task SqlServer_ConcurrentInstallmentSettlementsWithDifferentKeys_ShouldTriggerRowVersionAndAllowOnlyOneWinner()
	{
		var connectionString = GetConnectionString();
		if (!await IsSqlServerAvailableAsync(connectionString))
			return;

		var options = new DbContextOptionsBuilder<AcademyDbContext>()
			.UseSqlServer(connectionString)
			.Options;

		await using (var setupDb = new AcademyDbContext(options))
		{
			await setupDb.Database.EnsureDeletedAsync();
			await setupDb.Database.EnsureCreatedAsync();

			await setupDb.Database.ExecuteSqlInterpolatedAsync(
				$"INSERT INTO AcademyUnits (Id, Code, Name, TaxId, TimeZoneId, Active, CreatedAt) VALUES ({AcademyUnit.DefaultHeadquartersId}, {"HQ"}, {"Matriz"}, {"00000000000191"}, {"America/Sao_Paulo"}, {true}, {DateTime.UtcNow})");
		}

		Guid installmentId;
		await using (var seedDb = new AcademyDbContext(options))
		{
			var member = new Member(Guid.CreateVersion7(), "Aluno SQL Server", "12345678909", new DateOnly(1995, 1, 1));
			member.SignParQ();
			var plan = new Plan("Plano SQL Concurrency", 200m, 0m, 1, 5);
			var start = DateOnly.FromDateTime(DateTime.UtcNow);
			var enrollment = new Enrollment(member.Id, plan.Id, AcademyUnit.DefaultHeadquartersId, start, start.AddMonths(1), 200m);
			var installment = new Installment(enrollment.Id, AcademyUnit.DefaultHeadquartersId, 1, start, 200m);
			enrollment.Installments.Add(installment);

			seedDb.Members.Add(member);
			seedDb.Plans.Add(plan);
			seedDb.Enrollments.Add(enrollment);
			await seedDb.SaveChangesAsync();
			installmentId = installment.Id;
		}

		using var barrier = new Barrier(2);
		var domainService = new EnrollmentDomainService();

		async Task<Result<string>> SettleInParallelAsync(string key, EPaymentMethod method)
		{
			await using var db = new AcademyDbContext(options);
			var idempotency = new IdempotencyService(db, TimeProvider.System);

			return await idempotency.ExecuteAsync(
				key,
				key.PadRight(64, '0')[..64],
				async ct =>
				{
					var entity = await db.Installments
						.Include(i => i.Enrollment)
						.SingleAsync(i => i.Id == installmentId, ct);

					barrier.SignalAndWait(ct);

					domainService.SettleInstallment(entity, method, DateTime.UtcNow);
					db.TimelineEntries.Add(new TimelineEntry(
						entity.Enrollment.MemberId,
						null,
						"InstallmentPaid",
						"Parcela paga",
						"Concorrência SQL Server",
						DateTime.UtcNow,
						entity.Id,
						"Installment"));
					db.PaymentOutboxMessages.Add(new PaymentOutboxMessage(entity.Enrollment.MemberId, entity.Id));

					return Result<string>.Success("settled");
				});
		}

		var results = await Task.WhenAll(
			SettleInParallelAsync($"sql-conc-1-{Guid.NewGuid():N}", EPaymentMethod.Pix),
			SettleInParallelAsync($"sql-conc-2-{Guid.NewGuid():N}", EPaymentMethod.CreditCard));

		Assert.Single(results, r => r.IsSuccess);
		Assert.Single(results, r => !r.IsSuccess && r.Error!.Code == "payment_conflict");

		await using var verifyDb = new AcademyDbContext(options);
		Assert.Equal(1, await verifyDb.TimelineEntries.CountAsync(t => t.RelatedEntityId == installmentId));
		Assert.Equal(1, await verifyDb.PaymentOutboxMessages.CountAsync(o => o.InstallmentId == installmentId));
		await verifyDb.Database.EnsureDeletedAsync();
	}

	[Fact]
	public async Task SqlServer_ConcurrentRequestsWithSameIdempotencyKey_ShouldTrigger2601AndReplayWinnerCleanly()
	{
		var connectionString = GetConnectionString();
		if (!await IsSqlServerAvailableAsync(connectionString))
			return;

		var options = new DbContextOptionsBuilder<AcademyDbContext>()
			.UseSqlServer(connectionString)
			.Options;

		await using (var setupDb = new AcademyDbContext(options))
		{
			await setupDb.Database.EnsureDeletedAsync();
			await setupDb.Database.EnsureCreatedAsync();
		}

		var sharedKey = $"sql-idemp-{Guid.NewGuid():N}";
		var sharedFingerprint = "F".PadLeft(64, 'F');
		using var barrier = new Barrier(2);
		var executions = 0;

		async Task<Result<string>> ExecuteConcurrentIdempotentAsync()
		{
			await using var db = new AcademyDbContext(options);
			var idempotency = new IdempotencyService(db, TimeProvider.System);

			return await idempotency.ExecuteAsync(
				sharedKey,
				sharedFingerprint,
				ct =>
				{
					barrier.SignalAndWait(ct);
					var seq = Interlocked.Increment(ref executions);
					return Task.FromResult(Result<string>.Success($"winner-{seq}"));
				});
		}

		var results = await Task.WhenAll(
			ExecuteConcurrentIdempotentAsync(),
			ExecuteConcurrentIdempotentAsync());

		Assert.All(results, r => Assert.True(r.IsSuccess));
		Assert.Equal(results[0].Value, results[1].Value);

		await using var verifyDb = new AcademyDbContext(options);
		Assert.Equal(1, await verifyDb.IdempotencyRecords.CountAsync(r => r.Key == sharedKey));
		await verifyDb.Database.EnsureDeletedAsync();
	}
}