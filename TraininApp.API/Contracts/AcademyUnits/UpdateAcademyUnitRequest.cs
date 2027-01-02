namespace TraininApp.API.Contracts.AcademyUnits
{
	public sealed record UpdateAcademyUnitRequest(
		string Code,
		string Name,
		string TaxId,
		string TimeZoneId,
		TimeOnly? OpeningTime = null,
		TimeOnly? ClosingTime = null,
		int? MaxSimultaneousCapacity = null,
		int? DefaultSessionDurationMinutes = null);
}
