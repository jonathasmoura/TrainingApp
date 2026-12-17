using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using TraininApp.Application.Common;
using TraininApp.Application.Exceptions;
using TraininApp.Domain.Entities;
using TraininApp.Infrastructure.Persistence;
using TraininApp.Infrastructure.Services;
using Xunit;

namespace TraininApp.Tests.Integration;


public sealed class SqliteRowVersionTestInterceptor : SaveChangesInterceptor
{
	public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
		DbContextEventData eventData,
		InterceptionResult<int> result,
		CancellationToken cancellationToken = default)
	{
		if (eventData.Context is not null)
		{
			foreach (var entry in eventData.Context.ChangeTracker.Entries()
				.Where(e => e.State is EntityState.Added or EntityState.Modified))
			{
				foreach (var property in entry.Properties.Where(p => p.Metadata.IsConcurrencyToken && p.Metadata.ClrType == typeof(byte[])))
				{
					property.CurrentValue = Guid.NewGuid().ToByteArray();
				}
			}
		}

		return base.SavingChangesAsync(eventData, result, cancellationToken);
	}
}