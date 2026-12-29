namespace TraininApp.API.Contracts.Members;

public sealed record CreateMemberRequest(
	string UserName,
	string Email,
	string MobilePhone,
	string Password,
	string Name,
	string TaxId,
	DateOnly BirthDate,
	string? GuardianName,
	string? GuardianTaxId,
	Guid? HomeUnitId = null);
