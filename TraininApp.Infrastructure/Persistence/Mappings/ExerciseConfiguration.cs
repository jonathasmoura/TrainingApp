using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TraininApp.Domain.Entities;

namespace TraininApp.Infrastructure.Persistence.Mappings;

public sealed class ExerciseConfiguration : IEntityTypeConfiguration<Exercise>
{
	public void Configure(EntityTypeBuilder<Exercise> builder)
	{
		builder.Property(x => x.Name).HasMaxLength(100).IsRequired();
		builder.HasIndex(x => x.Name).IsUnique().HasFilter("[Active] = 1");
		builder.Property(x => x.Equipment).HasMaxLength(100).IsRequired();
		builder.Property(x => x.VideoUrl).HasMaxLength(500);
	}
}
