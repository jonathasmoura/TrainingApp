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
			var memberUserId = Guid.CreateVersion7();
			seedDb.Users.Add(new ApplicationUser
			{
				Id = memberUserId,
				UserName = $"sql-conc-{memberUserId:N}@traininapp.local",
				NormalizedUserName = $"SQL-CONC-{memberUserId:N}@TRAININAPP.LOCAL",
				Email = $"sql-conc-{memberUserId:N}@traininapp.local",
				NormalizedEmail = $"SQL-CONC-{memberUserId:N}@TRAININAPP.LOCAL",
				SecurityStamp = Guid.NewGuid().ToString()
			});

			var member = new Member(memberUserId, "Aluno SQL Server", "12345678909", new DateOnly(1995, 1, 1));
			member.SignParQ(DateTime.UtcNow);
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

	[Fact]
	public async Task SqlServer_ConcurrentWorkoutPlanPrescriptionsForSameMember_ShouldAllowOnlyOneActivePlanAndUniqueVersions()
	{
		var connectionString = GetConnectionString();
		Assert.True(await IsSqlServerAvailableAsync(connectionString), "SQL Server / LocalDB deve estar disponível para executar o teste de concorrência real.");

		var options = new DbContextOptionsBuilder<AcademyDbContext>()
			.UseSqlServer(connectionString, sql => sql.CommandTimeout(10))
			.Options;

		await using (var setupDb = new AcademyDbContext(options))
		{
			await setupDb.Database.EnsureDeletedAsync();
			await setupDb.Database.EnsureCreatedAsync();

			await setupDb.Database.ExecuteSqlInterpolatedAsync(
				$"INSERT INTO AcademyUnits (Id, Code, Name, TaxId, TimeZoneId, Active, CreatedAt) VALUES ({AcademyUnit.DefaultHeadquartersId}, {"HQ"}, {"Matriz"}, {"00000000000191"}, {"America/Sao_Paulo"}, {true}, {DateTime.UtcNow})");
		}

		try
		{
			Guid memberId;
			Guid professionalId;
			Guid exerciseId;

			await using (var seedDb = new AcademyDbContext(options))
			{
				var memberUserId = Guid.CreateVersion7();
				var professionalUserId = Guid.CreateVersion7();

				seedDb.Users.AddRange(
					new ApplicationUser { Id = memberUserId, UserName = $"wp-m-{memberUserId:N}@t.local", NormalizedUserName = $"WP-M-{memberUserId:N}@T.LOCAL", Email = $"wp-m-{memberUserId:N}@t.local", NormalizedEmail = $"WP-M-{memberUserId:N}@T.LOCAL", SecurityStamp = Guid.NewGuid().ToString() },
					new ApplicationUser { Id = professionalUserId, UserName = $"wp-p-{professionalUserId:N}@t.local", NormalizedUserName = $"WP-P-{professionalUserId:N}@T.LOCAL", Email = $"wp-p-{professionalUserId:N}@t.local", NormalizedEmail = $"WP-P-{professionalUserId:N}@T.LOCAL", SecurityStamp = Guid.NewGuid().ToString() });

				var member = new Member(memberUserId, "Aluno Concorrência Treino", "33344455566", new DateOnly(1994, 6, 10));
				member.SignParQ(DateTime.UtcNow);

				var professional = new Professional(professionalUserId, "Prof Concorrência Treino", "77788899900", "CREF-777888", DateOnly.FromDateTime(DateTime.UtcNow.AddYears(1)), "Força");
				var plan = new Plan("Plano SQL Treino", 180m, 0m, 1, 5);
				var exercise = new Exercise("Terra Convencional", EMuscleGroup.Back, "Barra", EDifficultyLevel.Advanced);
				var start = DateOnly.FromDateTime(DateTime.UtcNow);
				var enrollment = new Enrollment(member.Id, plan.Id, AcademyUnit.DefaultHeadquartersId, start, start.AddMonths(1), 180m);

				seedDb.Members.Add(member);
				seedDb.Professionals.Add(professional);
				seedDb.Plans.Add(plan);
				seedDb.Exercises.Add(exercise);
				seedDb.Enrollments.Add(enrollment);
				await seedDb.SaveChangesAsync();

				memberId = member.Id;
				professionalId = professional.Id;
				exerciseId = exercise.Id;
			}

			using var barrier = new Barrier(2);
			using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
			var startDate = DateOnly.FromDateTime(DateTime.UtcNow);

			async Task<(bool Won, bool ControlledConflict)> PrescribeInParallelAsync(string goal)
			{
				await using var db = new AcademyDbContext(options);
				var repo = new TraininApp.Infrastructure.Repositories.WorkoutPlanRepository(db, TimeProvider.System);
				var uow = new TraininApp.Infrastructure.Persistence.UnitOfWork(db);
				var timeline = new TimelineService(db, TimeProvider.System);
				var domainService = new WorkoutPlanDomainService();
				var handler = new TraininApp.Application.Features.WorkoutPlans.CreateWorkoutPlanHandler(repo, domainService, timeline, uow, TimeProvider.System);

				var command = new TraininApp.Application.Features.WorkoutPlans.CreateWorkoutPlanCommand(
					memberId,
					professionalId,
					goal,
					null,
					startDate,
					startDate.AddDays(30),
					[new TraininApp.Application.Features.WorkoutPlans.WorkoutItemCommand(exerciseId, "A", 1, 4, 8, 80m, 90)]);

				try
				{
					barrier.SignalAndWait(cts.Token);
					var result = await handler.Handle(command, cts.Token);
					return (result.IsSuccess, false);
				}
				catch (Exception ex) when (ex is TraininApp.Application.Exceptions.ConcurrencyConflictException or TraininApp.Application.Exceptions.UniqueConstraintViolationException)
				{
					return (false, true);
				}
			}

			var outcomes = await Task.WhenAll(
				Task.Run(() => PrescribeInParallelAsync("Prescrição Paralela 1"), cts.Token),
				Task.Run(() => PrescribeInParallelAsync("Prescrição Paralela 2"), cts.Token));

			Assert.All(outcomes, o => Assert.True(o.Won || o.ControlledConflict));
			var winnersCount = outcomes.Count(o => o.Won);
			Assert.InRange(winnersCount, 1, 2);

			await using var verifyDb = new AcademyDbContext(options);
			var activePlans = await verifyDb.WorkoutPlans
				.Where(wp => wp.MemberId == memberId && wp.Status == EWorkoutPlanStatus.Active)
				.ToListAsync();
			Assert.Single(activePlans);
			Assert.Equal(winnersCount, activePlans[0].Version);

			var distinctVersions = await verifyDb.WorkoutPlans
				.Where(wp => wp.MemberId == memberId)
				.Select(wp => wp.Version)
				.Distinct()
				.CountAsync();
			var totalPlans = await verifyDb.WorkoutPlans.CountAsync(wp => wp.MemberId == memberId);
			Assert.Equal(winnersCount, totalPlans);
			Assert.Equal(totalPlans, distinctVersions);
		}
		finally
		{
			await using var cleanupDb = new AcademyDbContext(options);
			await cleanupDb.Database.EnsureDeletedAsync();
		}
	}
}