using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TraininApp.Domain.Entities;

namespace TraininApp.Infrastructure.Persistence.Mappings;

public sealed class ProfessionalConfiguration : IEntityTypeConfiguration<Professional>
{
	public void Configure(EntityTypeBuilder<Professional> builder)
	{
		builder.HasIndex(x => x.TaxId).IsUnique().HasFilter("[Active] = 1");
		builder.HasIndex(x => x.LicenseNumber).IsUnique().HasFilter("[Active] = 1");
		builder.HasIndex(x => x.UserId).IsUnique().HasFilter("[Active] = 1");

		builder.Property(x => x.Name).HasMaxLength(150).IsRequired();
		builder.Property(x => x.TaxId).HasMaxLength(14).IsRequired();
		builder.Property(x => x.LicenseNumber).HasMaxLength(30).IsRequired();
		builder.Property(x => x.Specialty).HasMaxLength(100).IsRequired();

		builder.HasOne<ApplicationUser>()
			.WithOne()
			.HasForeignKey<Professional>(x => x.UserId)
			.OnDelete(DeleteBehavior.Restrict);
	}
}
