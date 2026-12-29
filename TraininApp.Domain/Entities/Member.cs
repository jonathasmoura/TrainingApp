using TraininApp.Domain.Common;

namespace TraininApp.Domain.Entities;

public sealed class Member : BaseEntity
{
	private Member() { }

	public Member(
		Guid userId,
		string name,
		string taxId,
		DateOnly birthDate,
		string? guardianName = null,
		string? guardianTaxId = null,
		Guid? homeUnitId = null)
	{
		UserId = userId;
		Name = name;
		TaxId = taxId;
		BirthDate = birthDate;
		GuardianName = guardianName;
		GuardianTaxId = guardianTaxId;
		HomeUnitId = homeUnitId ?? AcademyUnit.DefaultHeadquartersId;
	}

	public Guid UserId { get; private set; }
	public Guid HomeUnitId { get; private set; }
	public string Name { get; private set; } = string.Empty;
	public string TaxId { get; private set; } = string.Empty;
	public DateOnly BirthDate { get; private set; }
	public string? GuardianName { get; private set; }
	public string? GuardianTaxId { get; private set; }
	public bool ParQSigned { get; private set; }
	public DateTime? ParQSignedAtUtc { get; private set; }

	public void Update(
		string name,
		string taxId,
		DateOnly birthDate,
		string? guardianName,
		string? guardianTaxId,
		bool parQ,
		DateTime utcNow)
	{
		var normalizedUtc = NormalizeUtc(utcNow);

		Name = name;
		TaxId = taxId;
		BirthDate = birthDate;
		GuardianName = guardianName;
		GuardianTaxId = guardianTaxId;

		if (parQ && (!ParQSigned || ParQSignedAtUtc is null))
		{
			RenewParQ(normalizedUtc);
		}
		else if (!parQ)
		{
			ParQSigned = false;
			ParQSignedAtUtc = null;
		}

		UpdatedAt = normalizedUtc;
	}

	public void Update(
		string name,
		DateOnly birthDate,
		string? guardianName,
		string? guardianTaxId,
		bool parQ,
		DateTime utcNow)
		=> Update(name, TaxId, birthDate, guardianName, guardianTaxId, parQ, utcNow);

	public bool ChangeHomeUnit(Guid newHomeUnitId, DateTime utcNow)
	{
		if (newHomeUnitId == Guid.Empty)
			throw new DomainException("A unidade de destino é obrigatória.");

		if (HomeUnitId == newHomeUnitId)
			return false;

		HomeUnitId = newHomeUnitId;
		UpdatedAt = NormalizeUtc(utcNow);
		return true;
	}

	/// <summary>
	/// Assinatura inicial e renovação seguem a mesma regra determinística de domínio (validade de 12 meses).
	/// </summary>
	public void SignParQ(DateTime utcNow) => RenewParQ(utcNow);

	public void RenewParQ(DateTime utcNow)
	{
		var normalizedUtc = NormalizeUtc(utcNow);
		ParQSigned = true;
		ParQSignedAtUtc = normalizedUtc;
		UpdatedAt = normalizedUtc;
	}

	/// <summary>
	/// Política de legado: registros com ParQSigned == true mas ParQSignedAtUtc == null são considerados expirados
	/// e exigem renovação formal antes de nova matrícula ou check-in.
	/// </summary>
	public DateOnly? GetParQExpirationLocalDate()
	{
		if (!ParQSigned || ParQSignedAtUtc is null)
			return null;

		return DateOnly.FromDateTime(ParQSignedAtUtc.Value).AddYears(1);
	}

	public bool IsParQValid(DateOnly currentLocalDate)
	{
		var expirationDate = GetParQExpirationLocalDate();
		return expirationDate.HasValue && currentLocalDate < expirationDate.Value;
	}

	private static DateTime NormalizeUtc(DateTime utcNow) =>
		utcNow.Kind == DateTimeKind.Utc
			? utcNow
			: DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
}
