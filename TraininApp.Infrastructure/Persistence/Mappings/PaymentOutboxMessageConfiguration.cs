using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TraininApp.Domain.Entities;

namespace TraininApp.Infrastructure.Persistence.Mappings;

public sealed class PaymentOutboxMessageConfiguration : IEntityTypeConfiguration<PaymentOutboxMessage>
{
	public void Configure(EntityTypeBuilder<PaymentOutboxMessage> builder)
	{
		builder.Property(x => x.CreatedAtUtc).IsRequired();
		builder.Property(x => x.LastError).HasMaxLength(256);
		builder.Property(x => x.RowVersion).IsRowVersion();

		builder.HasIndex(x => new
		{
			x.ProcessedAtUtc,
			x.DeadLetteredAtUtc,
			x.NextAttemptAtUtc,
			x.ClaimedAtUtc,
			x.CreatedAtUtc
		});
	}
}
