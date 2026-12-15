using TraininApp.Domain.Common;
using TraininApp.Domain.Enums;

namespace TraininApp.Domain.Entities;

public sealed class AcademyUnit : BaseEntity
{
	public static readonly Guid DefaultHeadquartersId = Guid.Parse("01900000-0000-7000-8000-000000000001");
	public const string DefaultTimeZoneId = "America/Sao_Paulo";

	private AcademyUnit() { }

	public AcademyUnit(
		string code,
		string name,
		string taxId,
		string timeZoneId = DefaultTimeZoneId,
		Guid? id = null)
		: base(id ?? Guid.CreateVersion7())
	{
		var normalizedTimeZone = NormalizeAndValidateTimeZone(timeZoneId);

		Code = code.Trim().ToUpperInvariant();
		Name = name.Trim();
		TaxId = taxId.Trim();
		TimeZoneId = normalizedTimeZone;
	}

	public string Code { get; private set; } = string.Empty;
	public string Name { get; private set; } = string.Empty;
	public string TaxId { get; private set; } = string.Empty;
	public string TimeZoneId { get; private set; } = DefaultTimeZoneId;

	public void Update(string code, string name, string taxId, string timeZoneId)
	{
		var normalizedTimeZone = NormalizeAndValidateTimeZone(timeZoneId);

		Code = code.Trim().ToUpperInvariant();
		Name = name.Trim();
		TaxId = taxId.Trim();
		TimeZoneId = normalizedTimeZone;
		UpdatedAt = DateTime.UtcNow;
	}

	public DateOnly GetLocalDate(DateTimeOffset utcNow)
	{
		var timeZone = ResolveTimeZone();
		var localDateTime = TimeZoneInfo.ConvertTime(utcNow, timeZone);
		return DateOnly.FromDateTime(localDateTime.DateTime);
	}

	private TimeZoneInfo ResolveTimeZone()
	{
		if (TimeZoneInfo.TryFindSystemTimeZoneById(TimeZoneId, out var tz))
			return tz;

		return TimeZoneInfo.FindSystemTimeZoneById(DefaultTimeZoneId);
	}

	private static string NormalizeAndValidateTimeZone(string timeZoneId)
	{
		if (string.IsNullOrWhiteSpace(timeZoneId))
			throw new DomainException("O fuso horário da unidade é obrigatório.");

		var trimmed = timeZoneId.Trim();
		if (!TimeZoneInfo.TryFindSystemTimeZoneById(trimmed, out _))
			throw new DomainException($"Fuso horário inválido: '{trimmed}'.");

		return trimmed;
	}
}

