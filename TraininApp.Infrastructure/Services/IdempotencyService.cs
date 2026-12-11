using Microsoft.EntityFrameworkCore;
using TraininApp.Application.Common;
using TraininApp.Application.Interfaces;
using TraininApp.Infrastructure.Persistence;

namespace TraininApp.Infrastructure.Services;

public sealed class IdempotencyService(AcademyDbContext db) : IIdempotencyService
{
	public async Task<Result> ExecuteAsync(
		string key,
		string requestFingerprint,
		Func<CancellationToken, Task<Result>> operation,
		CancellationToken cancellationToken = default)
	{
		await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
		var existing = await FindAsync(key, cancellationToken);
		if (existing is not null)
		{
			await transaction.RollbackAsync(cancellationToken);
			return existing.RequestFingerprint == requestFingerprint
				? Result.Success()
				: Result.Failure("idempotency_conflict", "Idempotency-Key was already used for a different request.");
		}

		var result = await operation(cancellationToken);
		if (!result.IsSuccess)
		{
			await transaction.RollbackAsync(cancellationToken);
			return result;
		}

		db.IdempotencyRecords.Add(new IdempotencyRecord(key, requestFingerprint));
		try
		{
			await db.SaveChangesAsync(cancellationToken);
			await transaction.CommitAsync(cancellationToken);
			return result;
		}
		catch (DbUpdateConcurrencyException)
		{
			await transaction.RollbackAsync(cancellationToken);
			existing = await FindAsync(key, cancellationToken);
			if (existing is not null) return ResolveDuplicate(existing, requestFingerprint);
			return Result.Failure("payment_conflict", "The installment was modified by another request.");
		}
		catch (DbUpdateException)
		{
			await transaction.RollbackAsync(cancellationToken);
			existing = await FindAsync(key, cancellationToken);
			if (existing is not null) return ResolveDuplicate(existing, requestFingerprint);
			throw;
		}
	}

	private Task<IdempotencyRecord?> FindAsync(string key, CancellationToken cancellationToken) =>
		db.IdempotencyRecords.AsNoTracking().SingleOrDefaultAsync(record => record.Key == key, cancellationToken);

	private static Result ResolveDuplicate(IdempotencyRecord record, string requestFingerprint) =>
		record.RequestFingerprint == requestFingerprint
			? Result.Success()
			: Result.Failure("idempotency_conflict", "Idempotency-Key was already used for a different request.");
}

