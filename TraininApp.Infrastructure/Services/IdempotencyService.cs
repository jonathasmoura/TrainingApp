using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using System.Text.Json;
using TraininApp.Application.Common;
using TraininApp.Application.Exceptions;
using TraininApp.Application.Interfaces;
using TraininApp.Infrastructure.Persistence;

namespace TraininApp.Infrastructure.Services;

public sealed class IdempotencyService(
	AcademyDbContext db,
	TimeProvider timeProvider) : IIdempotencyService
{
	private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);

	public async Task<Result> ExecuteAsync(
		string key,
		string requestFingerprint,
		Func<CancellationToken, Task<Result>> operation,
		CancellationToken cancellationToken = default)
	{
		var typedResult = await ExecuteAsync<object?>(
			key,
			requestFingerprint,
			async ct =>
			{
				var opResult = await operation(ct);
				return opResult.IsSuccess
					? Result<object?>.Success(null)
					: Result<object?>.Failure(opResult.Error!.Code, opResult.Error!.Message);
			},
			cancellationToken);

		return typedResult.IsSuccess
			? Result.Success()
			: Result.Failure(typedResult.Error!.Code, typedResult.Error!.Message);
	}

	public async Task<Result<T>> ExecuteAsync<T>(
		string key,
		string requestFingerprint,
		Func<CancellationToken, Task<Result<T>>> operation,
		CancellationToken cancellationToken = default)
	{
		IDbContextTransaction? transaction = db.Database.IsRelational()
			? await db.Database.BeginTransactionAsync(cancellationToken)
			: null;

		try
		{
			var existing = await FindAsync(key, cancellationToken);
			if (existing is not null)
			{
				if (transaction is not null)
					await transaction.RollbackAsync(cancellationToken);

				return ResolveDuplicate<T>(existing, requestFingerprint);
			}

			var result = await operation(cancellationToken);
			if (!result.IsSuccess)
			{
				if (transaction is not null)
					await transaction.RollbackAsync(cancellationToken);

				return result;
			}

			var serializedPayload = result.Value is null
				? null
				: JsonSerializer.Serialize(result.Value, SerializerOptions);

			var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
			db.IdempotencyRecords.Add(new IdempotencyRecord(
				key: key,
				requestFingerprint: requestFingerprint,
				createdAtUtc: nowUtc,
				responsePayloadJson: serializedPayload,
				statusCode: 200));

			try
			{
				await db.SaveChangesAsync(cancellationToken);
				if (transaction is not null)
					await transaction.CommitAsync(cancellationToken);

				return result;
			}
			catch (Exception ex) when (ex is ConcurrencyConflictException or DbUpdateConcurrencyException)
			{
				if (transaction is not null)
					await transaction.RollbackAsync(cancellationToken);

				db.ChangeTracker.Clear();

				existing = await FindAsync(key, cancellationToken);
				if (existing is not null)
					return ResolveDuplicate<T>(existing, requestFingerprint);

				return Result<T>.Failure("payment_conflict", "A parcela foi modificada por outra requisição concorrente.");
			}
			catch (Exception ex) when (ex is UniqueConstraintViolationException or DbUpdateException)
			{
				if (transaction is not null)
					await transaction.RollbackAsync(cancellationToken);

				db.ChangeTracker.Clear();

				existing = await FindAsync(key, cancellationToken);
				if (existing is not null)
					return ResolveDuplicate<T>(existing, requestFingerprint);

				throw;
			}
		}
		finally
		{
			if (transaction is not null)
				await transaction.DisposeAsync();
		}
	}

	private Task<IdempotencyRecord?> FindAsync(string key, CancellationToken cancellationToken) =>
		db.IdempotencyRecords
			.AsNoTracking()
			.SingleOrDefaultAsync(record => record.Key == key, cancellationToken);

	private static Result<T> ResolveDuplicate<T>(IdempotencyRecord record, string requestFingerprint)
	{
		if (record.RequestFingerprint != requestFingerprint)
		{
			return Result<T>.Failure(

				"idempotency_conflict",
				"Idempotency-Key já foi utilizada para uma requisição com parâmetros diferentes.");
		}

		if (string.IsNullOrWhiteSpace(record.ResponsePayloadJson))
			return Result<T>.Success(default!);

		var deserialized = JsonSerializer.Deserialize<T>(record.ResponsePayloadJson, SerializerOptions);
		return Result<T>.Success(deserialized!);
	}
}

