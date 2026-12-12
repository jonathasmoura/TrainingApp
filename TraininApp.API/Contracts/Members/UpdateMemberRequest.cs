namespace TraininApp.API.Contracts.Members;

public sealed record UpdateMemberRequest(string Name, string TaxId, DateOnly BirthDate, string? GuardianName, string? GuardianTaxId, bool ParQSigned);
