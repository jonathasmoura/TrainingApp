using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TraininApp.Domain.Entities;

namespace TraininApp.Infrastructure.Persistence.Mappings;

public sealed class RefreshTokenConfiguration : IEntityTypeConfiguration<RefreshToken>
{
	public void Configure(EntityTypeBuilder<RefreshToken> builder)
	{
		builder.Property(x => x.TokenHash).HasMaxLength(64).IsRequired();
		builder.Property(x => x.CreatedAtUtc).IsRequired();
		builder.Property(x => x.ExpiresAtUtc).IsRequired();
		builder.Property(x => x.RevokedReason).HasMaxLength(50).IsRequired(false);
		builder.Property(x => x.RowVersion).IsRowVersion();

		builder.HasIndex(x => x.TokenHash).IsUnique();
		builder.HasIndex(x => new { x.UserId, x.ExpiresAtUtc });

		builder.HasOne<ApplicationUser>()
			.WithMany()
			.HasForeignKey(x => x.UserId)
			.OnDelete(DeleteBehavior.Cascade);
	}
}
