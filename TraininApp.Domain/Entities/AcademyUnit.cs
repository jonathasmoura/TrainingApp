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
		ApplyValues(code, name, taxId, timeZoneId);
	}

	public string Code { get; private set; } = string.Empty;
	public string Name { get; private set; } = string.Empty;
	public string TaxId { get; private set; } = string.Empty;
	public string TimeZoneId { get; private set; } = DefaultTimeZoneId;

	public void Update(string code, string name, string taxId, string timeZoneId)
	{
		ApplyValues(code, name, taxId, timeZoneId);
		UpdatedAt = DateTime.UtcNow;
	}

	public void Update(string code, string name, string taxId, string timeZoneId, DateTime utcNow)
	{
		ApplyValues(code, name, taxId, timeZoneId);
		UpdatedAt = utcNow;
	}

	public DateOnly GetLocalDate(DateTimeOffset utcNow)
	{
		var timeZone = ResolveTimeZone();
		var localDateTime = TimeZoneInfo.ConvertTime(utcNow, timeZone);
		return DateOnly.FromDateTime(localDateTime.DateTime);
	}

	private void ApplyValues(string code, string name, string taxId, string timeZoneId)
	{
		if (string.IsNullOrWhiteSpace(code))
			throw new DomainException("O código da unidade é obrigatório.");

		if (string.IsNullOrWhiteSpace(name))
			throw new DomainException("O nome da unidade é obrigatório.");

		var normalizedTaxId = NormalizeTaxId(taxId);
		if (string.IsNullOrWhiteSpace(normalizedTaxId))
			throw new DomainException("O CNPJ da unidade é obrigatório.");

		var normalizedTimeZone = NormalizeAndValidateTimeZone(timeZoneId);

		Code = code.Trim().ToUpperInvariant();
		Name = name.Trim();
		TaxId = normalizedTaxId;
		TimeZoneId = normalizedTimeZone;
	}

	private TimeZoneInfo ResolveTimeZone()
	{
		if (TryResolveSystemTimeZone(TimeZoneId, out var tz))
			return tz;

		return TimeZoneInfo.FindSystemTimeZoneById(DefaultTimeZoneId);
	}

	public static string NormalizeTaxId(string? taxId)
	{
		if (string.IsNullOrWhiteSpace(taxId))
			return string.Empty;

		return new string(taxId.Where(char.IsDigit).ToArray());
	}

	public static string NormalizeAndValidateTimeZone(string? timeZoneId)
	{
		if (string.IsNullOrWhiteSpace(timeZoneId))
			throw new DomainException("O fuso horário da unidade é obrigatório.");

		var trimmed = timeZoneId.Trim();
		if (!TryResolveSystemTimeZone(trimmed, out _))
			throw new DomainException($"Fuso horário inválido: '{trimmed}'.");

		if (TimeZoneInfo.TryConvertWindowsIdToIanaId(trimmed, out var canonicalIana) && !string.IsNullOrWhiteSpace(canonicalIana))
			return canonicalIana;

		return trimmed;
	}

	private static bool TryResolveSystemTimeZone(string timeZoneId, out TimeZoneInfo timeZone)
	{
		if (TimeZoneInfo.TryFindSystemTimeZoneById(timeZoneId, out timeZone!))
			return true;

		if (TimeZoneInfo.TryConvertIanaIdToWindowsId(timeZoneId, out var windowsId)
			&& TimeZoneInfo.TryFindSystemTimeZoneById(windowsId, out timeZone!))
			return true;

		timeZone = null!;
		return false;
	}
}

