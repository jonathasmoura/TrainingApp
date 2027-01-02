using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TraininApp.Domain.Entities;

namespace TraininApp.Infrastructure.Persistence.Mappings;

public sealed class IdempotencyRecordConfiguration : IEntityTypeConfiguration<IdempotencyRecord>
{
	public void Configure(EntityTypeBuilder<IdempotencyRecord> builder)
	{
		builder.HasIndex(x => x.Key).IsUnique();
		builder.Property(x => x.Key).HasMaxLength(128).IsRequired();
		builder.Property(x => x.RequestFingerprint).HasMaxLength(64).IsRequired();
		builder.Property(x => x.ResponsePayloadJson);
		builder.Property(x => x.StatusCode).HasDefaultValue(200);
		builder.Property(x => x.CreatedAtUtc).IsRequired();
	}
}
