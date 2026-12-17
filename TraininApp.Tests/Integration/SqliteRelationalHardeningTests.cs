using Microsoft.EntityFrameworkCore;
using TraininApp.Application.Common;
using TraininApp.Application.Exceptions;
using TraininApp.Domain.Entities;
using TraininApp.Infrastructure.Persistence;
using TraininApp.Infrastructure.Services;
using Xunit;

namespace TraininApp.Tests.Integration;


public sealed class SqliteRelationalHardeningTests
{
	[Fact]
	public async Task SaveChangesAsync_WhenDuplicateIdempotencyKeyInsertedInSqlite_ShouldThrowUniqueConstraintViolationWithConstraintName()
	{
		await using var factory = await SqliteRelationalDbContextFactory.CreateAsync();

		await using (var db1 = factory.CreateContext())
		{
			db1.IdempotencyRecords.Add(new IdempotencyRecord("dup-sqlite-key", "A".PadLeft(64, 'A'), DateTime.UtcNow));
			await db1.SaveChangesAsync();
		}

		await using var db2 = factory.CreateContext();
		db2.IdempotencyRecords.Add(new IdempotencyRecord("dup-sqlite-key", "B".PadLeft(64, 'B'), DateTime.UtcNow));

		var ex = await Assert.ThrowsAsync<UniqueConstraintViolationException>(() => db2.SaveChangesAsync());
		Assert.Equal(DbUniqueConstraintNames.IdempotencyRecordsKey, ex.ConstraintName);
	}

	[Fact]
	public async Task IdempotencyService_WhenOperationFailsMidTransactionInSqlite_ShouldRollbackAllSideEffectsAtomically()
	{
		await using var factory = await SqliteRelationalDbContextFactory.CreateAsync();

		var memberId = Guid.CreateVersion7();
		var installmentId = Guid.CreateVersion7();

		await using (var db = factory.CreateContext())
		{
			var service = new IdempotencyService(db, TimeProvider.System);

			await Assert.ThrowsAsync<InvalidOperationException>(() =>
				service.ExecuteAsync<string>(
					key: "rollback-sqlite-key",
					requestFingerprint: "C".PadLeft(64, 'C'),
					operation: async ct =>
					{
						db.TimelineEntries.Add(new TimelineEntry(
							memberId: memberId,
							professionalId: null,
							eventType: "InstallmentPaid",
							title: "Pagamento",
							description: "Teste rollback",
							occurredAtUtc: DateTime.UtcNow,
							relatedEntityId: installmentId,
							relatedEntityType: "Installment"));

						db.PaymentOutboxMessages.Add(new PaymentOutboxMessage(memberId, installmentId));
						await db.SaveChangesAsync(ct);

						throw new InvalidOperationException("Falha simulada antes do commit.");
					}));
		}

		await using var verifyDb = factory.CreateContext();
		Assert.Equal(0, await verifyDb.TimelineEntries.CountAsync());
		Assert.Equal(0, await verifyDb.PaymentOutboxMessages.CountAsync());
		Assert.Equal(0, await verifyDb.IdempotencyRecords.CountAsync());
	}

	[Fact]
	public async Task IdempotencyService_WhenSameKeyReplayedInSqlite_ShouldReturnSnapshotWithoutDuplicatingRecords()
	{
		await using var factory = await SqliteRelationalDbContextFactory.CreateAsync();
		const string key = "replay-sqlite-key";
		var fingerprint = "D".PadLeft(64, 'D');

		await using (var db1 = factory.CreateContext())
		{
			var service1 = new IdempotencyService(db1, TimeProvider.System);
			var first = await service1.ExecuteAsync(
				key,
				fingerprint,
				_ => Task.FromResult(Result<string>.Success("snapshot-ok")));

			Assert.True(first.IsSuccess);
			Assert.Equal("snapshot-ok", first.Value);
		}

		await using (var db2 = factory.CreateContext())
		{
			var service2 = new IdempotencyService(db2, TimeProvider.System);
			var replay = await service2.ExecuteAsync<string>(
				key,
				fingerprint,
				_ => throw new InvalidOperationException("Operação não deveria ser executada no replay."));

			Assert.True(replay.IsSuccess);
			Assert.Equal("snapshot-ok", replay.Value);

			var conflict = await service2.ExecuteAsync<string>(
				key,
				"E".PadLeft(64, 'E'),
				_ => Task.FromResult(Result<string>.Success("outro-payload")));

			Assert.False(conflict.IsSuccess);
			Assert.Equal("idempotency_conflict", conflict.Error!.Code);
		}
	}
}