using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TraininApp.Domain.Entities;

namespace TraininApp.Infrastructure.Persistence.Mappings;

public sealed class AcademyUnitConfiguration : IEntityTypeConfiguration<AcademyUnit>
{
	public void Configure(EntityTypeBuilder<AcademyUnit> builder)
	{
		builder.Property(x => x.Code).HasMaxLength(20).IsRequired();
		builder.Property(x => x.Name).HasMaxLength(150).IsRequired();
		builder.Property(x => x.TaxId).HasMaxLength(14).IsRequired();
		builder.Property(x => x.TimeZoneId).HasMaxLength(64).IsRequired();
		builder.Property(x => x.OpeningTime).HasColumnType("time");
		builder.Property(x => x.ClosingTime).HasColumnType("time");
		builder.Property(x => x.MaxSimultaneousCapacity);
		builder.Property(x => x.DefaultSessionDurationMinutes)
			.HasDefaultValue(AcademyUnit.DefaultDwellMinutes)
			.IsRequired();

		builder.HasIndex(x => x.Code).IsUnique().HasFilter("[Active] = 1");
		builder.HasIndex(x => x.TaxId).IsUnique().HasFilter("[Active] = 1");
	}
}
