namespace TraininApp.API.Contracts.Members;

public sealed record MemberResponse(
	Guid Id,
	string Name,
	string TaxId,
	DateOnly BirthDate,
	bool ParQSigned);
