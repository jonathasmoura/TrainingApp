using Microsoft.EntityFrameworkCore;
using System.Collections.Concurrent;
using System.Data;
using System.Reflection;
using TraininApp.Application.Interfaces;
using TraininApp.Infrastructure.Persistence;

namespace TraininApp.Infrastructure.Services;

public sealed class AcademyUnitConcurrencyService(AcademyDbContext db) : IAcademyUnitConcurrencyService
{
	private static readonly ConcurrentDictionary<Guid, SemaphoreSlim> InProcessLocks = new();
	private static readonly ConcurrentDictionary<Type, PropertyInfo?> IsSuccessPropertyCache = new();

	public async Task<TResult> ExecuteWithUnitLocksAsync<TResult>(
		IEnumerable<Guid> unitIds,
		Func<CancellationToken, Task<TResult>> action,
		CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(unitIds);
		ArgumentNullException.ThrowIfNull(action);

		// Ordenação determinística por GUID crescente previne deadlocks em transferências opostas (A <-> B).
		var orderedUnitIds = unitIds
			.Where(id => id != Guid.Empty)
			.Distinct()
			.OrderBy(id => id)
			.ToArray();

		if (db.Database.IsSqlServer())
		{
			if (db.Database.CurrentTransaction is not null)
			{
				foreach (var unitId in orderedUnitIds)
				{
					await db.Database.ExecuteSqlInterpolatedAsync(
						$"SELECT 1 FROM [AcademyUnits] WITH (UPDLOCK, HOLDLOCK) WHERE [Id] = {unitId}",
						cancellationToken);
				}

				return await action(cancellationToken);
			}

			await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
			try
			{
				foreach (var unitId in orderedUnitIds)
				{
					await db.Database.ExecuteSqlInterpolatedAsync(
						$"SELECT 1 FROM [AcademyUnits] WITH (UPDLOCK, HOLDLOCK) WHERE [Id] = {unitId}",
						cancellationToken);
				}

				var result = await action(cancellationToken);

				if (IsNegativeBusinessResult(result))
				{
					await SafeRollbackAsync(transaction);
					return result;
				}

				await transaction.CommitAsync(CancellationToken.None);
				return result;
			}
			catch
			{
				await SafeRollbackAsync(transaction);
				throw;
			}
		}

		// Fallback portável para providers relacionais/in-memory não-SQL Server (ex.: SQLite em testes)
		var acquiredSemaphores = new List<SemaphoreSlim>(orderedUnitIds.Length);
		try
		{
			foreach (var unitId in orderedUnitIds)
			{
				var semaphore = InProcessLocks.GetOrAdd(unitId, static _ => new SemaphoreSlim(1, 1));
				await semaphore.WaitAsync(cancellationToken);
				acquiredSemaphores.Add(semaphore);
			}

			return await action(cancellationToken);
		}
		finally
		{
			for (var i = acquiredSemaphores.Count - 1; i >= 0; i--)
				acquiredSemaphores[i].Release();
		}
	}

	private static bool IsNegativeBusinessResult<TResult>(TResult result)
	{
		if (result is null)
			return false;

		var prop = IsSuccessPropertyCache.GetOrAdd(
			result.GetType(),
			static type => type.GetProperty("IsSuccess", BindingFlags.Public | BindingFlags.Instance));

		return prop is not null && prop.PropertyType == typeof(bool) && prop.GetValue(result) is false;
	}

	private static async Task SafeRollbackAsync(Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction transaction)
	{
		try
		{
			await transaction.RollbackAsync(CancellationToken.None);
		}
		catch
		{
			// Preserva a exceção original caso o rollback também falhe; DisposeAsync fará a limpeza final.
		}
	}
}

