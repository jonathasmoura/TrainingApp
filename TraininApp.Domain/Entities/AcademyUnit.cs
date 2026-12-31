using TraininApp.Domain.Common;

namespace TraininApp.Domain.Entities;

public sealed class AcademyUnit : BaseEntity
{
	public static readonly Guid DefaultHeadquartersId = Guid.Parse("01900000-0000-7000-8000-000000000001");
	public const string DefaultTimeZoneId = "America/Sao_Paulo";
	public const int DefaultDwellMinutes = 90;

	private AcademyUnit() { }

	public AcademyUnit(
			string code,
			string name,
			string taxId,
			string timeZoneId,
			System.Guid? id)
			: this(code, name, taxId, timeZoneId, null, null, null, DefaultDwellMinutes, id)
	{
	}

	public AcademyUnit(
		string code,
		string name,
		string taxId,
		string timeZoneId = DefaultTimeZoneId,
		TimeOnly? openingTime = null,
		TimeOnly? closingTime = null,
		int? maxSimultaneousCapacity = null,
		int defaultSessionDurationMinutes = DefaultDwellMinutes,
		Guid? id = null)
		: base(id ?? Guid.CreateVersion7())
	{
		ApplyValues(
			code,
			name,
			taxId,
			timeZoneId,
			openingTime,
			closingTime,
			maxSimultaneousCapacity,
			defaultSessionDurationMinutes);
	}

	public string Code { get; private set; } = string.Empty;
	public string Name { get; private set; } = string.Empty;
	public string TaxId { get; private set; } = string.Empty;
	public string TimeZoneId { get; private set; } = DefaultTimeZoneId;
	public TimeOnly? OpeningTime { get; private set; }
	public TimeOnly? ClosingTime { get; private set; }
	public int? MaxSimultaneousCapacity { get; private set; }
	public int DefaultSessionDurationMinutes { get; private set; } = DefaultDwellMinutes;

	public void Update(
		string code,
		string name,
		string taxId,
		string timeZoneId,
		TimeOnly? openingTime = null,
		TimeOnly? closingTime = null,
		int? maxSimultaneousCapacity = null,
		int defaultSessionDurationMinutes = DefaultDwellMinutes)
	{
		ApplyValues(
			code,
			name,
			taxId,
			timeZoneId,
			openingTime,
			closingTime,
			maxSimultaneousCapacity,
			defaultSessionDurationMinutes);
		UpdatedAt = DateTime.UtcNow;
	}

	public void Update(
		string code,
		string name,
		string taxId,
		string timeZoneId,
		DateTime utcNow,
		TimeOnly? openingTime = null,
		TimeOnly? closingTime = null,
		int? maxSimultaneousCapacity = null,
		int defaultSessionDurationMinutes = DefaultDwellMinutes)
	{
		ApplyValues(
			code,
			name,
			taxId,
			timeZoneId,
			openingTime,
			closingTime,
			maxSimultaneousCapacity,
			defaultSessionDurationMinutes);
		UpdatedAt = utcNow;
	}

	public DateOnly GetLocalDate(DateTimeOffset utcNow)
	{
		var timeZone = ResolveTimeZone();
		var localDateTime = TimeZoneInfo.ConvertTime(utcNow, timeZone);
		return DateOnly.FromDateTime(localDateTime.DateTime);
	}

	public TimeOnly GetLocalTime(DateTimeOffset utcNow)
	{
		var timeZone = ResolveTimeZone();
		var localDateTime = TimeZoneInfo.ConvertTime(utcNow, timeZone);
		return TimeOnly.FromDateTime(localDateTime.DateTime);
	}

	public bool IsOpenAt(DateTimeOffset utcNow)
	{
		if (!OpeningTime.HasValue || !ClosingTime.HasValue)
			return true;

		var localTime = GetLocalTime(utcNow);
		return localTime >= OpeningTime.Value && localTime < ClosingTime.Value;
	}
	private void ApplyValues(
	string code,
	string name,
	string taxId,
	string timeZoneId,
	TimeOnly? openingTime,
	TimeOnly? closingTime,
	int? maxSimultaneousCapacity,
	int defaultSessionDurationMinutes)
	{
		if (string.IsNullOrWhiteSpace(code))
			throw new DomainException("O código da unidade é obrigatório.");

		if (string.IsNullOrWhiteSpace(name))
			throw new DomainException("O nome da unidade é obrigatório.");

		var normalizedTaxId = NormalizeTaxId(taxId);
		if (string.IsNullOrWhiteSpace(normalizedTaxId))
			throw new DomainException("O CNPJ da unidade é obrigatório.");

		var normalizedTimeZone = NormalizeAndValidateTimeZone(timeZoneId);

		if (openingTime.HasValue != closingTime.HasValue)
			throw new DomainException("Os horários de abertura e fechamento da unidade devem ser informados em conjunto.");

		if (openingTime.HasValue && closingTime.HasValue && openingTime.Value >= closingTime.Value)
			throw new DomainException("O horário de abertura deve ser anterior ao horário de fechamento.");

		if (maxSimultaneousCapacity.HasValue && maxSimultaneousCapacity.Value <= 0)
			throw new DomainException("A capacidade máxima simultânea da unidade deve ser maior que zero.");

		if (defaultSessionDurationMinutes is < 15 or > 480)
			throw new DomainException("A duração média da sessão deve estar entre 15 e 480 minutos.");

		Code = code.Trim().ToUpperInvariant();
		Name = name.Trim();
		TaxId = normalizedTaxId;
		TimeZoneId = normalizedTimeZone;
		OpeningTime = openingTime;
		ClosingTime = closingTime;
		MaxSimultaneousCapacity = maxSimultaneousCapacity;
		DefaultSessionDurationMinutes = defaultSessionDurationMinutes;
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
