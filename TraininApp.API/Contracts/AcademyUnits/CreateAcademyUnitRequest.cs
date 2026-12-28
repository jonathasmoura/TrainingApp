namespace TraininApp.API.Contracts.AcademyUnits
{
	public sealed record CreateAcademyUnitRequest(
		string Code,
		string Name,
		string TaxId,
		string TimeZoneId = "America/Sao_Paulo");
}
