using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TraininApp.Domain.Entities;

namespace TraininApp.Infrastructure.Persistence.Mappings;

public sealed class TimelineEntryConfiguration : IEntityTypeConfiguration<TimelineEntry>
{
	public void Configure(EntityTypeBuilder<TimelineEntry> builder)
	{
		builder.ToTable("TimelineEntries");
		builder.HasKey(x => x.Id);

		builder.Property(x => x.EventType).IsRequired().HasMaxLength(100);
		builder.Property(x => x.Title).IsRequired().HasMaxLength(200);
		builder.Property(x => x.Description).IsRequired().HasMaxLength(1000);
		builder.Property(x => x.OccurredAtUtc).IsRequired();

		builder.HasIndex(x => new { x.MemberId, x.OccurredAtUtc });
		builder.HasIndex(x => new { x.ProfessionalId, x.OccurredAtUtc });
	}
}
