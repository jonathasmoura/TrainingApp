using Microsoft.EntityFrameworkCore;
using System.Collections.Concurrent;
using System.Data;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;
using TraininApp.Application.Interfaces;
using TraininApp.Domain.Entities;
using TraininApp.Infrastructure.Persistence;

namespace TraininApp.Infrastructure.Services;

public sealed class AcademyUnitConcurrencyService(AcademyDbContext db) : IAcademyUnitConcurrencyService
{
	private static readonly ConcurrentDictionary<Guid, SemaphoreSlim> InProcessLocks = new();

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
				await transaction.CommitAsync(cancellationToken);
				return result;
			}
			catch
			{
				await transaction.RollbackAsync(cancellationToken);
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
}
