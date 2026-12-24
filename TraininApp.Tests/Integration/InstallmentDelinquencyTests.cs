using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using TraininApp.Application.Features.Installments;
using TraininApp.Domain.Entities;
using TraininApp.Domain.Enums;
using TraininApp.Infrastructure.Persistence;
using TraininApp.Infrastructure.Repositories;
using TraininApp.Infrastructure.Services;
using Xunit;

namespace TraininApp.Tests.Integration;

public sealed class InstallmentDelinquencyTests : IAsyncLifetime
{
	private readonly SqliteConnection connection;
	private readonly DbContextOptions<AcademyDbContext> dbOptions;

	public InstallmentDelinquencyTests()
	{
		connection = new SqliteConnection("Data Source=:memory:");
		connection.Open();
		using var cmd = connection.CreateCommand();
		cmd.CommandText = "PRAGMA foreign_keys = ON;";
		cmd.ExecuteNonQuery();

		dbOptions = new DbContextOptionsBuilder<AcademyDbContext>()
			.UseSqlite(connection)
			.ReplaceService<IModelCustomizer, SqliteRowVersionModelCustomizer>()
			.AddInterceptors(new SqliteRowVersionTestInterceptor())
			.ConfigureWarnings(w => w.Ignore(RelationalEventId.PendingModelChangesWarning))
			.Options;
	}

	public async Task InitializeAsync()
	{
		await using var db = new AcademyDbContext(dbOptions);
		await db.Database.EnsureCreatedAsync();
	}

	public async Task DisposeAsync()
	{
		await connection.DisposeAsync();
	}

	[Fact]
	public async Task MarkOverdueInstallments_TransitionsPastDuePendingOnlyAndIsIdempotent()
	{
		var fixedUtcNow = new DateTimeOffset(2026, 12, 22, 1, 30, 0, TimeSpan.Zero);
		var fakeTimeProvider = new FixedTimeProvider(fixedUtcNow);

		var unit = new AcademyUnit("DELQ-01", "Unidade Fuso SP", "11222333000181", "America/Sao_Paulo");
		var memberUserId = Guid.CreateVersion7();
		var memberUser = new ApplicationUser
		{
			Id = memberUserId,
			UserName = $"delq-{memberUserId:N}",
			NormalizedUserName = $"DELQ-{memberUserId:N}".ToUpperInvariant(),
			Email = $"delq-{memberUserId:N}@example.test",
			NormalizedEmail = $"DELQ-{memberUserId:N}@EXAMPLE.TEST".ToUpperInvariant(),
			FirstName = "Aluno",
			LastName = "Inadimplente",
			EmailConfirmed = true,
			SecurityStamp = Guid.NewGuid().ToString("N")
		};
		var member = new Member(memberUserId, "Aluno Teste", "12345678901", new DateOnly(1990, 1, 1), homeUnitId: unit.Id);
		member.SignParQ(DateTime.UtcNow);

		var plan = new Plan("Plano Mensal Teste", 200m, 0m, 1, 5);
		var enrollment = new Enrollment(member.Id, plan.Id, unit.Id, new DateOnly(2026, 11, 1), new DateOnly(2027, 2, 1), 200m);

		var overdueCandidate = new Installment(enrollment.Id, unit.Id, 1, new DateOnly(2026, 12, 20), 200m);
		var dueTodayLocal = new Installment(enrollment.Id, unit.Id, 2, new DateOnly(2026, 12, 21), 200m);

		var alreadyPaid = new Installment(enrollment.Id, unit.Id, 3, new DateOnly(2026, 11, 20), 200m);
		alreadyPaid.Settle(EPaymentMethod.Pix, fixedUtcNow.AddDays(-30).UtcDateTime);

		var alreadyCanceled = new Installment(enrollment.Id, unit.Id, 4, new DateOnly(2026, 11, 25), 200m);
		alreadyCanceled.Cancel();

		enrollment.Installments.Add(overdueCandidate);
		enrollment.Installments.Add(dueTodayLocal);
		enrollment.Installments.Add(alreadyPaid);
		enrollment.Installments.Add(alreadyCanceled);

		await using (var seedDb = new AcademyDbContext(dbOptions))
		{
			seedDb.Users.Add(memberUser);
			seedDb.AcademyUnits.Add(unit);
			seedDb.Members.Add(member);
			seedDb.Plans.Add(plan);
			seedDb.Enrollments.Add(enrollment);
			await seedDb.SaveChangesAsync();
		}

		int firstRunCount;
		await using (var run1Db = new AcademyDbContext(dbOptions))
		{
			var handler = CreateHandler(run1Db, fakeTimeProvider);
			firstRunCount = await handler.Handle(new MarkOverdueInstallmentsCommand(), CancellationToken.None);
		}

		Assert.Equal(1, firstRunCount);

		int secondRunCount;
		await using (var run2Db = new AcademyDbContext(dbOptions))
		{
			var handler = CreateHandler(run2Db, fakeTimeProvider);
			secondRunCount = await handler.Handle(new MarkOverdueInstallmentsCommand(), CancellationToken.None);
		}

		Assert.Equal(0, secondRunCount);

		await using var verifyDb = new AcademyDbContext(dbOptions);
		var installments = await verifyDb.Installments.AsNoTracking().ToListAsync();

		Assert.Equal(EInstallmentStatus.Overdue, installments.Single(i => i.Id == overdueCandidate.Id).Status);
		Assert.Equal(EInstallmentStatus.Pending, installments.Single(i => i.Id == dueTodayLocal.Id).Status);
		Assert.Equal(EInstallmentStatus.Paid, installments.Single(i => i.Id == alreadyPaid.Id).Status);
		Assert.Equal(EInstallmentStatus.Canceled, installments.Single(i => i.Id == alreadyCanceled.Id).Status);

		var timelines = await verifyDb.TimelineEntries.AsNoTracking()
			.Where(t => t.MemberId == member.Id && t.RelatedEntityType == "Installment")
			.ToListAsync();

		var entry = Assert.Single(timelines);
		Assert.Equal(overdueCandidate.Id, entry.RelatedEntityId);
		Assert.Equal("InstallmentOverdue", entry.EventType);
	}

	private static MarkOverdueInstallmentsHandler CreateHandler(AcademyDbContext db, TimeProvider timeProvider) =>
		new(
			new InstallmentRepository(db),
			new AcademyUnitRepository(db),
			new DelinquencyAuditService(db, timeProvider),
			new UnitOfWork(db),
			timeProvider);

	private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
	{
		public override DateTimeOffset GetUtcNow() => utcNow;
	}
}
