using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TraininApp.Domain.Entities;

namespace TraininApp.Infrastructure.Persistence.Mappings;

public sealed class WorkoutItemConfiguration : IEntityTypeConfiguration<WorkoutItem>
{
	public void Configure(EntityTypeBuilder<WorkoutItem> builder)
	{
		builder.Property(x => x.Split).HasMaxLength(30).IsRequired();
		builder.Property(x => x.Order).IsRequired();
		builder.Property(x => x.Sets).IsRequired();
		builder.Property(x => x.Repetitions).IsRequired();
		builder.Property(x => x.Weight).HasPrecision(10, 2);
		builder.Property(x => x.RestSeconds).IsRequired();
		builder.Property(x => x.Notes).HasMaxLength(300);

		builder.HasIndex(x => new { x.WorkoutPlanId, x.Split, x.Order });

		builder.HasOne(x => x.Exercise)
			.WithMany()
			.HasForeignKey(x => x.ExerciseId)
			.OnDelete(DeleteBehavior.Restrict);
	}
}
