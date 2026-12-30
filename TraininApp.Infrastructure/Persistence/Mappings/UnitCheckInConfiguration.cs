using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TraininApp.Domain.Entities;

namespace TraininApp.Infrastructure.Persistence.Mappings;

public sealed class UnitCheckInConfiguration : IEntityTypeConfiguration<UnitCheckIn>
{
	public void Configure(EntityTypeBuilder<UnitCheckIn> builder)
	{
		builder.ToTable("UnitCheckIns");
		builder.HasKey(x => x.Id);

		builder.Property(x => x.UnitId).IsRequired();
		builder.Property(x => x.MemberId).IsRequired();
		builder.Property(x => x.EnrollmentId).IsRequired();
		builder.Property(x => x.LocalDate).IsRequired();
		builder.Property(x => x.CheckedInAtUtc).IsRequired();

		builder.HasIndex(x => new { x.UnitId, x.MemberId, x.LocalDate })
			.HasDatabaseName(DbUniqueConstraintNames.UnitCheckInsUnitIdMemberIdLocalDate)
			.IsUnique();

		builder.HasIndex(x => new { x.UnitId, x.CheckedInAtUtc, x.Id });
		builder.HasIndex(x => new { x.MemberId, x.CheckedInAtUtc });

		builder.HasOne<AcademyUnit>()
			.WithMany()
			.HasForeignKey(x => x.UnitId)
			.OnDelete(DeleteBehavior.Restrict);

		builder.HasOne<Member>()
			.WithMany()
			.HasForeignKey(x => x.MemberId)
			.OnDelete(DeleteBehavior.Restrict);

		builder.HasOne<Enrollment>()
			.WithMany()
			.HasForeignKey(x => x.EnrollmentId)
			.OnDelete(DeleteBehavior.Restrict);
	}
}
