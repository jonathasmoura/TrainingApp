using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TraininApp.Domain.Entities;

namespace TraininApp.Infrastructure.Persistence.Mappings;

public sealed class WorkoutPlanConfiguration : IEntityTypeConfiguration<WorkoutPlan>
{
	public void Configure(EntityTypeBuilder<WorkoutPlan> builder)
	{
		builder.Property(x => x.Goal).HasMaxLength(200).IsRequired();
		builder.Property(x => x.Notes).HasMaxLength(1000);
		builder.Property(x => x.Version).IsRequired();
		builder.Property(x => x.Status).IsRequired();
		builder.Property(x => x.ClosedAt);
		builder.Property(x => x.RowVersion).IsRowVersion();

		builder.HasIndex(x => x.MemberId)
			.HasDatabaseName(DbUniqueConstraintNames.WorkoutPlansMemberIdActive)
			.IsUnique()
			.HasFilter("[Status] = 0 AND [Active] = 1");

		builder.HasIndex(x => new { x.MemberId, x.Version })
			.HasDatabaseName(DbUniqueConstraintNames.WorkoutPlansMemberIdVersion)
			.IsUnique()
			.HasFilter("[Active] = 1");

		builder.HasOne<Member>()
			.WithMany()
			.HasForeignKey(x => x.MemberId)
			.OnDelete(DeleteBehavior.Restrict);

		builder.HasOne<Professional>()
			.WithMany()
			.HasForeignKey(x => x.ProfessionalId)
			.OnDelete(DeleteBehavior.Restrict);

		builder.HasMany(x => x.Items)
			.WithOne()
			.HasForeignKey(x => x.WorkoutPlanId)
			.OnDelete(DeleteBehavior.Restrict);
	}
}
