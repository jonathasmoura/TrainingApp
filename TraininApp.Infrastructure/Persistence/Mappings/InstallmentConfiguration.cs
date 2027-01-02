using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TraininApp.Domain.Entities;

namespace TraininApp.Infrastructure.Persistence.Mappings;

public sealed class InstallmentConfiguration : IEntityTypeConfiguration<Installment>
{
	public void Configure(EntityTypeBuilder<Installment> builder)
	{
		builder.Property(x => x.RowVersion).IsRowVersion();
		builder.Property(x => x.UnitId).HasDefaultValue(AcademyUnit.DefaultHeadquartersId);

		builder.HasOne<AcademyUnit>()
			.WithMany()
			.HasForeignKey(x => x.UnitId)
			.OnDelete(DeleteBehavior.Restrict);

		builder.HasIndex(x => new { x.UnitId, x.Status, x.DueDate });
		builder.Property(x => x.IsCancellationFee).HasDefaultValue(false);
	}
}
