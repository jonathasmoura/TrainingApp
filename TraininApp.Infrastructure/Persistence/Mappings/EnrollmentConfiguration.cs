using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TraininApp.Domain.Entities;

namespace TraininApp.Infrastructure.Persistence.Mappings;

public sealed class EnrollmentConfiguration : IEntityTypeConfiguration<Enrollment>
{
	public void Configure(EntityTypeBuilder<Enrollment> builder)
	{
		builder.Property(x => x.RowVersion).IsRowVersion();
		builder.Property(x => x.HomeUnitId).HasDefaultValue(AcademyUnit.DefaultHeadquartersId);

		builder.HasOne<AcademyUnit>()
			.WithMany()
			.HasForeignKey(x => x.HomeUnitId)
			.OnDelete(DeleteBehavior.Restrict);

		builder.HasMany(x => x.Installments)
			.WithOne(x => x.Enrollment)
			.HasForeignKey(x => x.EnrollmentId)
			.OnDelete(DeleteBehavior.Restrict);

		builder.HasIndex(x => x.MemberId).IsUnique().HasFilter("[Status] IN (0, 3) AND [Active] = 1");
		builder.HasIndex(x => new { x.HomeUnitId, x.Status, x.StartDate });
		builder.Property(x => x.FrozenAt);
	}
}
