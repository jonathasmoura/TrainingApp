using TraininApp.Domain.Common;
using TraininApp.Domain.Enums;

namespace TraininApp.Domain.Entities;

public sealed class AcademyUnit : BaseEntity
{
	public static readonly Guid DefaultHeadquartersId = Guid.Parse("01900000-0000-7000-8000-000000000001");

	private AcademyUnit() { }

	public AcademyUnit(
		string code,
		string name,
		string taxId,
		string timeZoneId = "America/Sao_Paulo",
		Guid? id = null)
		: base(id ?? Guid.CreateVersion7())
	{
		Code = code.Trim().ToUpperInvariant();
		Name = name.Trim();
		TaxId = taxId.Trim();
		TimeZoneId = timeZoneId.Trim();
	}

	public string Code { get; private set; } = string.Empty;
	public string Name { get; private set; } = string.Empty;
	public string TaxId { get; private set; } = string.Empty;
	public string TimeZoneId { get; private set; } = "America/Sao_Paulo";

	public void Update(string code, string name, string taxId, string timeZoneId)
	{
		Code = code.Trim().ToUpperInvariant();
		Name = name.Trim();
		TaxId = taxId.Trim();
		TimeZoneId = timeZoneId.Trim();
		UpdatedAt = DateTime.UtcNow;
	}
}

