using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using TraininApp.API.Realtime;
using TraininApp.Application.Abstractions;
using TraininApp.Application.Features.Enrollments;
using TraininApp.Application.Features.Installments;
using TraininApp.Application.Interfaces;
using TraininApp.Domain.Entities;
using TraininApp.Domain.Enums;
using TraininApp.Infrastructure.Persistence;
using TraininApp.Tests.Integration;
using Xunit;

public sealed class TransactionalResilienceTests(CustomWebApplicationFactory factory)
	: IClassFixture<CustomWebApplicationFactory>
{
	[Fact]
	public async Task SettleInstallment_WhenClientCancelsBeforeOperation_AbortsWithoutMutatingInstallment()
	{
		var seeded = await SeedEnrollmentAsync();
		var installment = seeded.Installments.First();

		using var cts = new CancellationTokenSource();
		await cts.CancelAsync();

		using var scope = factory.Services.CreateScope();
		var dispatcher = scope.ServiceProvider.GetRequiredService<IDispatcher>();

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
			dispatcher.Send(
				new SettleInstallmentCommand(installment.Id, EPaymentMethod.Pix, $"pre-cancel-{Guid.NewGuid():N}", false),
				cts.Token));

		using var verifyScope = factory.Services.CreateScope();
		var db = verifyScope.ServiceProvider.GetRequiredService<AcademyDbContext>();
		var persisted = await db.Installments.AsNoTracking().SingleAsync(i => i.Id == installment.Id);

		Assert.Equal(EInstallmentStatus.Pending, persisted.Status);
		Assert.Null(persisted.PaymentDate);
		Assert.Equal(0, await db.PaymentOutboxMessages.CountAsync(o => o.InstallmentId == installment.Id));
	}

	[Fact]
	public async Task SettleInstallment_WhenHttpRequestAbortsDuringCommit_CompletesAtomicallyWithTimelineOutboxAndIdempotency()
	{
		var seeded = await SeedEnrollmentAsync();
		var installment = seeded.Installments.First();
		var idempotencyKey = $"abort-commit-{Guid.NewGuid():N}";

		using var cts = new CancellationTokenSource();

		using var scope = factory.Services.CreateScope();
		var db = scope.ServiceProvider.GetRequiredService<AcademyDbContext>();
		db.SavingChanges += (_, _) => cts.Cancel();

		var dispatcher = scope.ServiceProvider.GetRequiredService<IDispatcher>();

		var result = await dispatcher.Send(
			new SettleInstallmentCommand(installment.Id, EPaymentMethod.Pix, idempotencyKey, false),
			cts.Token);

		Assert.True(result.IsSuccess);
		Assert.Equal(EInstallmentStatus.Paid, result.Value!.Status);

		using var verifyScope = factory.Services.CreateScope();
		var verifyDb = verifyScope.ServiceProvider.GetRequiredService<AcademyDbContext>();

		var persisted = await verifyDb.Installments.AsNoTracking().SingleAsync(i => i.Id == installment.Id);
		Assert.Equal(EInstallmentStatus.Paid, persisted.Status);
		Assert.Equal(1, await verifyDb.TimelineEntries.CountAsync(t => t.RelatedEntityId == installment.Id && t.EventType == "InstallmentPaid"));
		Assert.Equal(1, await verifyDb.PaymentOutboxMessages.CountAsync(o => o.InstallmentId == installment.Id));
		Assert.Equal(1, await verifyDb.IdempotencyRecords.CountAsync(r => r.Key == idempotencyKey));
	}

	[Fact]
	public async Task CancelEnrollment_WhenHttpRequestAbortsDuringCommit_CompletesAtomicallyWithTimeline()
	{
		var seeded = await SeedEnrollmentAsync();
		using var cts = new CancellationTokenSource();

		using var scope = factory.Services.CreateScope();
		var db = scope.ServiceProvider.GetRequiredService<AcademyDbContext>();
		db.SavingChanges += (_, _) => cts.Cancel();

		var dispatcher = scope.ServiceProvider.GetRequiredService<IDispatcher>();
		var result = await dispatcher.Send(new CancelEnrollmentCommand(seeded.EnrollmentId), cts.Token);

		Assert.True(result.IsSuccess);

		using var verifyScope = factory.Services.CreateScope();
		var verifyDb = verifyScope.ServiceProvider.GetRequiredService<AcademyDbContext>();
		var persisted = await verifyDb.Enrollments.AsNoTracking().SingleAsync(e => e.Id == seeded.EnrollmentId);

		Assert.Equal(EEnrollmentStatus.Canceled, persisted.Status);
		Assert.Equal(1, await verifyDb.TimelineEntries.CountAsync(t => t.RelatedEntityId == seeded.EnrollmentId && t.EventType == "EnrollmentCancelled"));
	}

	[Fact]
	public async Task SwitchPlan_WhenHttpRequestAbortsDuringCommit_CompletesAtomicallyWithTimeline()
	{
		var seeded = await SeedEnrollmentAsync();
		var newPlan = new Plan($"Plano Upgrade {Guid.NewGuid():N}", monthlyBaseAmount: 240m, enrollmentFee: 0m, durationMonths: 3, daysPerWeek: 6);

		using (var seedScope = factory.Services.CreateScope())
		{
			var seedDb = seedScope.ServiceProvider.GetRequiredService<AcademyDbContext>();
			seedDb.Plans.Add(newPlan);
			await seedDb.SaveChangesAsync();
		}

		using var cts = new CancellationTokenSource();

		using var scope = factory.Services.CreateScope();
		var db = scope.ServiceProvider.GetRequiredService<AcademyDbContext>();
		db.SavingChanges += (_, _) => cts.Cancel();

		var dispatcher = scope.ServiceProvider.GetRequiredService<IDispatcher>();
		var result = await dispatcher.Send(new SwitchPlanCommand(seeded.EnrollmentId, newPlan.Id, null, true), cts.Token);

		Assert.True(result.IsSuccess);

		using var verifyScope = factory.Services.CreateScope();
		var verifyDb = verifyScope.ServiceProvider.GetRequiredService<AcademyDbContext>();
		var oldEnrollment = await verifyDb.Enrollments.AsNoTracking().SingleAsync(e => e.Id == seeded.EnrollmentId);
		var createdEnrollment = await verifyDb.Enrollments.AsNoTracking().SingleAsync(e => e.Id == result.Value!.Id);

		Assert.Equal(EEnrollmentStatus.Closed, oldEnrollment.Status);
		Assert.Equal(EEnrollmentStatus.Active, createdEnrollment.Status);
		Assert.Equal(1, await verifyDb.TimelineEntries.CountAsync(t => t.RelatedEntityId == createdEnrollment.Id && t.EventType == "EnrollmentCreated"));
	}

	[Fact]
	public async Task SettleInstallment_WhenOutboxPersistenceFails_RollsBackInstallmentAndTimelineAtomically()
	{
		var seeded = await SeedEnrollmentAsync();
		var installment = seeded.Installments.First();

		using var scope = factory.Services.CreateScope();
		var db = scope.ServiceProvider.GetRequiredService<AcademyDbContext>();
		db.SavingChanges += (_, _) =>
		{
			if (db.ChangeTracker.Entries<PaymentOutboxMessage>().Any(e => e.State == EntityState.Added))
				throw new InvalidOperationException("Simulated outbox persistence failure.");
		};

		var dispatcher = scope.ServiceProvider.GetRequiredService<IDispatcher>();

		await Assert.ThrowsAsync<InvalidOperationException>(() =>
			dispatcher.Send(
				new SettleInstallmentCommand(installment.Id, EPaymentMethod.Pix, $"outbox-fail-{Guid.NewGuid():N}", false),
				CancellationToken.None));

		using var verifyScope = factory.Services.CreateScope();
		var verifyDb = verifyScope.ServiceProvider.GetRequiredService<AcademyDbContext>();
		var persisted = await verifyDb.Installments.AsNoTracking().SingleAsync(i => i.Id == installment.Id);

		Assert.Equal(EInstallmentStatus.Pending, persisted.Status);
		Assert.Null(persisted.PaymentDate);
		Assert.Equal(0, await verifyDb.TimelineEntries.CountAsync(t => t.RelatedEntityId == installment.Id && t.EventType == "InstallmentPaid"));
		Assert.Equal(0, await verifyDb.PaymentOutboxMessages.CountAsync(o => o.InstallmentId == installment.Id));
	}

	[Fact]
	public async Task PaymentOutboxProcessor_WhenMessageExceedsMaxAttempts_MovesMessageToDeadLetterQueue()
	{
		var seeded = await SeedEnrollmentAsync();
		var installment = seeded.Installments.First();
		var message = new PaymentOutboxMessage(seeded.MemberId, installment.Id);

		using (var seedScope = factory.Services.CreateScope())
		{
			var seedDb = seedScope.ServiceProvider.GetRequiredService<AcademyDbContext>();
			seedDb.PaymentOutboxMessages.Add(message);
			await seedDb.SaveChangesAsync();
		}

		var failingNotifier = new AlwaysFailingPaymentNotifier();
		var services = new ServiceCollection();
		services.AddScoped(_ =>
		{
			var scope = factory.Services.CreateScope();
			return scope.ServiceProvider.GetRequiredService<AcademyDbContext>();
		});
		services.AddSingleton<IPaymentNotifier>(failingNotifier);
		await using var provider = services.BuildServiceProvider();

		var processor = new PaymentOutboxProcessor(
			provider.GetRequiredService<IServiceScopeFactory>(),
			NullLogger<PaymentOutboxProcessor>.Instance);

		for (var attempt = 0; attempt < 6; attempt++)
		{
			using (var resetScope = factory.Services.CreateScope())
			{
				var resetDb = resetScope.ServiceProvider.GetRequiredService<AcademyDbContext>();
				var tracked = await resetDb.PaymentOutboxMessages.SingleAsync(m => m.Id == message.Id);
				if (tracked.NextAttemptAtUtc.HasValue)
					tracked.MarkFailed(tracked.LastError ?? "SimulatedFailure", DateTime.UtcNow.AddSeconds(-1));
				await resetDb.SaveChangesAsync();
			}

			using var runCts = new CancellationTokenSource(TimeSpan.FromMilliseconds(150));
			await processor.StartAsync(runCts.Token);
			await Task.Delay(80);
			await processor.StopAsync(CancellationToken.None);
		}

		using var verifyScope = factory.Services.CreateScope();
		var verifyDb = verifyScope.ServiceProvider.GetRequiredService<AcademyDbContext>();
		var deadLettered = await verifyDb.PaymentOutboxMessages.AsNoTracking().SingleAsync(m => m.Id == message.Id);

		Assert.NotNull(deadLettered.DeadLetteredAtUtc);
		Assert.Null(deadLettered.ProcessedAtUtc);
		Assert.Null(deadLettered.NextAttemptAtUtc);
	}

	private async Task<SeededEnrollment> SeedEnrollmentAsync()
	{
		var memberUserId = Guid.CreateVersion7();
		var member = new Member(memberUserId, $"Aluno Resiliencia {Guid.NewGuid():N}", $"RES-{Guid.NewGuid():N}"[..14], new DateOnly(1994, 6, 15));
		member.SignParQ(DateTime.UtcNow);
		var plan = new Plan($"Plano Resiliencia {Guid.NewGuid():N}", monthlyBaseAmount: 180m, enrollmentFee: 20m, durationMonths: 2, daysPerWeek: 5);
		var startDate = DateOnly.FromDateTime(DateTime.UtcNow);
		var enrollment = new Enrollment(
		member.Id,
		plan.Id,
		AcademyUnit.DefaultHeadquartersId,
		startDate,
		startDate.AddMonths(2),
		plan.MonthlyBaseAmount);
		var inst1 = new Installment(enrollment.Id, AcademyUnit.DefaultHeadquartersId, 1, startDate, 200m);
		var inst2 = new Installment(enrollment.Id, AcademyUnit.DefaultHeadquartersId, 2, startDate.AddMonths(1), 180m);
		enrollment.Installments.Add(inst1);
		enrollment.Installments.Add(inst2);
		using var scope = factory.Services.CreateScope();
		var db = scope.ServiceProvider.GetRequiredService<AcademyDbContext>();
		db.Members.Add(member);
		db.Plans.Add(plan);
		db.Enrollments.Add(enrollment);
		await db.SaveChangesAsync();
		return new SeededEnrollment(memberUserId, member.Id, enrollment.Id, enrollment.Installments.ToList());
	}
	private sealed class AlwaysFailingPaymentNotifier : IPaymentNotifier
	{
		public Task NotifyAsync(Guid outboxMessageId, Guid memberId, Guid installmentId, CancellationToken cancellationToken = default)
		=> throw new HttpRequestException("Simulated downstream gateway failure.");
	}
	private sealed record SeededEnrollment(
	Guid MemberUserId,
	Guid MemberId,
	Guid EnrollmentId,
	IReadOnlyList<Installment> Installments);
}