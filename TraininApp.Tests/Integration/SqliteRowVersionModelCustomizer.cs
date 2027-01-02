using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace TraininApp.Tests.Integration;

public sealed class SqliteRowVersionModelCustomizer(ModelCustomizerDependencies dependencies)
	: RelationalModelCustomizer(dependencies)
{
	public override void Customize(ModelBuilder modelBuilder, DbContext context)
	{
		base.Customize(modelBuilder, context);

		foreach (var property in modelBuilder.Model.GetEntityTypes()
			.SelectMany(e => e.GetProperties())
			.Where(p => p.IsConcurrencyToken && p.ClrType == typeof(byte[])))
		{
			property.SetDefaultValueSql("X'0000000000000001'");
		}
	}
}