namespace TraininApp.API.Contracts.AcademyUnits
{
	public sealed record CreateAcademyUnitRequest(
		string Code,
		string Name,
		string TaxId,
		string TimeZoneId = "America/Sao_Paulo",
		TimeOnly? OpeningTime = null,
		TimeOnly? ClosingTime = null,
		int? MaxSimultaneousCapacity = null,
		int? DefaultSessionDurationMinutes = null);
}
