using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TraininApp.Domain.Entities;

namespace TraininApp.Infrastructure.Persistence.Mappings;

public sealed class MemberConfiguration : IEntityTypeConfiguration<Member>
{
	public void Configure(EntityTypeBuilder<Member> builder)
	{
		builder.HasIndex(x => x.TaxId).IsUnique().HasFilter("[Active] = 1");
		builder.HasIndex(x => x.UserId).IsUnique().HasFilter("[Active] = 1");
		builder.HasIndex(x => x.HomeUnitId);

		builder.Property(x => x.HomeUnitId).HasDefaultValue(AcademyUnit.DefaultHeadquartersId);
		builder.Property(x => x.Name).HasMaxLength(150).IsRequired();
		builder.Property(x => x.TaxId).HasMaxLength(14).IsRequired();
		builder.Property(x => x.GuardianName).HasMaxLength(150);
		builder.Property(x => x.GuardianTaxId).HasMaxLength(14);
		builder.Property(x => x.ParQSignedAtUtc);

		builder.HasOne<AcademyUnit>()
			.WithMany()
			.HasForeignKey(x => x.HomeUnitId)
			.OnDelete(DeleteBehavior.Restrict);

		builder.HasOne<ApplicationUser>()
			.WithOne()
			.HasForeignKey<Member>(x => x.UserId)
			.OnDelete(DeleteBehavior.Restrict);
	}
}
