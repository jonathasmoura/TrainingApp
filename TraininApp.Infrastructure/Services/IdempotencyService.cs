using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using System.Text.Json;
using TraininApp.Application.Abstractions;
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
				await SafeRollbackAsync(transaction);
				return ResolveDuplicate<T>(existing, requestFingerprint);
			}

			var result = await operation(cancellationToken);
			if (!result.IsSuccess)
			{
				await SafeRollbackAsync(transaction);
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

			using var commitCts = IrreversibleOperationPolicy.CreateCommitTokenSource();

			try
			{
				await db.SaveChangesAsync(commitCts.Token);
			}
			catch (Exception ex) when (ex is ConcurrencyConflictException or DbUpdateConcurrencyException)
			{
				await SafeRollbackAsync(transaction);
				db.ChangeTracker.Clear();

				var reconciled = await TryReconcileExistingAsync<T>(key, requestFingerprint);
				if (reconciled is not null)
					return reconciled;

				return Result<T>.Failure("payment_conflict", "A parcela foi modificada por outra requisição concorrente.");
			}
			catch (Exception ex) when (ex is UniqueConstraintViolationException or DbUpdateException)
			{
				await SafeRollbackAsync(transaction);
				db.ChangeTracker.Clear();

				var reconciled = await TryReconcileExistingAsync<T>(key, requestFingerprint);
				if (reconciled is not null)
					return reconciled;

				throw;
			}

			try
			{
				if (transaction is not null)
					await transaction.CommitAsync(commitCts.Token);

				return result;
			}
			catch (Exception commitEx)
			{
				await SafeRollbackAsync(transaction);
				db.ChangeTracker.Clear();

				try
				{
					var reconciled = await TryReconcileExistingAsync<T>(key, requestFingerprint);
					if (reconciled is not null)
						return reconciled;
				}
				catch (Exception reconcileEx)
				{
					throw new InvalidOperationException(
						$"O resultado do commit para a chave de idempotência '{key}' é indeterminado e a reconciliação falhou.",
						new AggregateException(commitEx, reconcileEx));
				}

				throw;
			}
		}
		finally
		{
			if (transaction is not null)
				await transaction.DisposeAsync();
		}
	}

	private async Task<Result<T>?> TryReconcileExistingAsync<T>(string key, string requestFingerprint)
	{
		using var reconcileCts = IrreversibleOperationPolicy.CreateReconciliationTokenSource();
		var existing = await FindAsync(key, reconcileCts.Token);
		return existing is null ? null : ResolveDuplicate<T>(existing, requestFingerprint);
	}

	private static async Task SafeRollbackAsync(IDbContextTransaction? transaction)
	{
		if (transaction is null)
			return;

		try
		{
			using var rollbackCts = IrreversibleOperationPolicy.CreateReconciliationTokenSource();
			await transaction.RollbackAsync(rollbackCts.Token);
		}
		catch
		{
			// Se a transação já foi efetivada ou abortada pelo servidor, DisposeAsync concluirá a limpeza.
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
