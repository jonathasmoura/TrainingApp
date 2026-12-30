using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TraininApp.Domain.Entities;
using TraininApp.Domain.Enums;

namespace TraininApp.Infrastructure.Persistence.Mappings;

public sealed class PlanConfiguration : IEntityTypeConfiguration<Plan>
{
	public void Configure(EntityTypeBuilder<Plan> builder)
	{
		builder.Property(x => x.Name).HasMaxLength(100).IsRequired();
		builder.Property(x => x.CancellationFeePercentage).HasPrecision(5, 2);
		builder.Property(x => x.AccessScope)
			.HasDefaultValue(EPlanAccessScope.SingleUnit)
			.HasSentinel((EPlanAccessScope)0);

		builder.HasIndex(x => x.Name).IsUnique().HasFilter("[Active] = 1");
	}
}
