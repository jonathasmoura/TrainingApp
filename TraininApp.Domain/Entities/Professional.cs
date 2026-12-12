using TraininApp.Domain.Common;
using TraininApp.Domain.Enums;

namespace TraininApp.Domain.Entities;

public sealed class Professional : BaseEntity
{
	private Professional() { }
	public Professional(Guid userId, string name, string taxId, string licenseNumber, DateOnly licenseExpirationDate, string specialty) { UserId = userId; Name = name; TaxId = taxId; LicenseNumber = licenseNumber; LicenseExpirationDate = licenseExpirationDate; Specialty = specialty; Status = EProfessionalStatus.Active; }
	public Guid UserId { get; private set; }
	public string Name { get; private set; } = string.Empty;
	public string TaxId { get; private set; } = string.Empty;
	public string LicenseNumber { get; private set; } = string.Empty;
	public DateOnly LicenseExpirationDate { get; private set; }
	public string Specialty { get; private set; } = string.Empty;
	public EProfessionalStatus Status { get; private set; }
	public void Update(string name, DateOnly licenseExpirationDate, EProfessionalStatus status, string specialty) { Name = name; LicenseExpirationDate = licenseExpirationDate; Status = status; Specialty = specialty; UpdatedAt = DateTime.UtcNow; }
}

