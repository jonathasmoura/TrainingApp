using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using TraininApp.Application.Features.Enrollments;
using TraininApp.Domain.Common;
using TraininApp.Domain.Entities;
using TraininApp.Domain.Enums;
using TraininApp.Domain.Services;
using TraininApp.Infrastructure.Persistence;
using TraininApp.Infrastructure.Repositories;
using TraininApp.Infrastructure.Services;
using Xunit;

namespace TraininApp.Tests.Application;

public sealed class CloseExpiredEnrollmentsHandlerTests
{
	private static AcademyDbContext CreateInMemoryContext()
	{
		var options = new DbContextOptionsBuilder<AcademyDbContext>()
			.UseInMemoryDatabase(Guid.NewGuid().ToString())
			.Options;

		return new AcademyDbContext(options);
	}

	[Fact]
	public async Task Handle_RespectsUnitTimeZones_RecordsTimelineAndIsIdempotent()
	{
		await using var db = CreateInMemoryContext();

		// 2026-02-01 02:30 UTC:
		// - Em America/Sao_Paulo (UTC-3): 2026-01-31 23:30 (ainda vigente)
		// - Em Europe/London (UTC+0): 2026-02-01 02:30 (expirada)
		var fakeTime = new FakeTimeProvider(new DateTimeOffset(2026, 2, 1, 2, 30, 0, TimeSpan.Zero));

		var spUnit = new AcademyUnit("SP01", "Unidade SP", "11111111000111", "America/Sao_Paulo");
		var londonUnit = new AcademyUnit("LDN01", "Unidade Londres", "22222222000122", "Europe/London");
		db.AcademyUnits.AddRange(spUnit, londonUnit);

		var memberSp = Guid.CreateVersion7();
		var memberLondon = Guid.CreateVersion7();
		var planId = Guid.CreateVersion7();

		var spEnrollment = new Enrollment(memberSp, planId, spUnit.Id, new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 31), 100m);
		var londonEnrollment = new Enrollment(memberLondon, planId, londonUnit.Id, new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 31), 100m);
		var pendingInstallment = new Installment(londonEnrollment.Id, londonUnit.Id, 1, new DateOnly(2026, 1, 15), 100m);
		londonEnrollment.Installments.Add(pendingInstallment);

		db.Enrollments.AddRange(spEnrollment, londonEnrollment);
		await db.SaveChangesAsync();

		var enrollmentRepo = new EnrollmentRepository(db);
		var unitRepo = new AcademyUnitRepository(db);
		var timelineService = new TimelineService(db, fakeTime);
		var handler = new CloseExpiredEnrollmentsHandler(
			enrollmentRepo,
			unitRepo,
			timelineService,
			new TestUnitOfWork(db),
			fakeTime,
			NullLogger<CloseExpiredEnrollmentsHandler>.Instance);

		var firstClosedCount = await handler.Handle(new CloseExpiredEnrollmentsCommand(), CancellationToken.None);

		Assert.Equal(1, firstClosedCount);
		Assert.Equal(EEnrollmentStatus.Active, spEnrollment.Status);
		Assert.Equal(EEnrollmentStatus.Closed, londonEnrollment.Status);
		Assert.Equal(EInstallmentStatus.Pending, londonEnrollment.Installments.Single().Status);

		var timelineEntries = await db.TimelineEntries.ToListAsync();
		var entry = Assert.Single(timelineEntries);
		Assert.Equal("EnrollmentClosed", entry.EventType);
		Assert.Equal(memberLondon, entry.MemberId);
		Assert.Equal(londonEnrollment.Id, entry.RelatedEntityId);

		var secondClosedCount = await handler.Handle(new CloseExpiredEnrollmentsCommand(), CancellationToken.None);
		Assert.Equal(0, secondClosedCount);
		Assert.Single(await db.TimelineEntries.ToListAsync());
	}

	private sealed class TestUnitOfWork(AcademyDbContext db) : TraininApp.Application.Interfaces.IUnitOfWork
	{
		public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
			=> db.SaveChangesAsync(cancellationToken);
	}
}