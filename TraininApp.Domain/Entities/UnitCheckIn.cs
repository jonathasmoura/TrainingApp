using TraininApp.Domain.Common;
using TraininApp.Domain.Enums;

namespace TraininApp.Domain.Entities;

public sealed class UnitCheckIn : BaseEntity
{
	private UnitCheckIn() { }

	public UnitCheckIn(
		Guid unitId,
		Guid memberId,
		Guid enrollmentId,
		DateTimeOffset checkedInAtUtc,
		DateOnly localDate,
		Guid? authorizedByUserId = null,
		Guid? id = null)
		: base(id ?? Guid.CreateVersion7())
	{
		if (unitId == Guid.Empty)
			throw new DomainException("A unidade do check-in é obrigatória.");

		if (memberId == Guid.Empty)
			throw new DomainException("O membro do check-in é obrigatório.");

		if (enrollmentId == Guid.Empty)
			throw new DomainException("A matrícula do check-in é obrigatória.");

		if (authorizedByUserId.HasValue && authorizedByUserId.Value == Guid.Empty)
			throw new DomainException("O identificador do usuário autorizador é inválido.");

		UnitId = unitId;
		MemberId = memberId;
		EnrollmentId = enrollmentId;
		CheckedInAtUtc = checkedInAtUtc;
		LocalDate = localDate;
		AuthorizedByUserId = authorizedByUserId;
	}

	public Guid UnitId { get; private set; }
	public Guid MemberId { get; private set; }
	public Guid EnrollmentId { get; private set; }
	public DateTimeOffset CheckedInAtUtc { get; private set; }
	public DateOnly LocalDate { get; private set; }
	public Guid? AuthorizedByUserId { get; private set; }
}

