using TraininApp.Domain.Common;
using TraininApp.Domain.Enums;

namespace TraininApp.Domain.Entities;

public sealed class Enrollment : BaseEntity
{
	private Enrollment() { }

	public Enrollment(
		Guid memberId,
		Guid planId,
		DateOnly startDate,
		DateOnly endDate,
		decimal agreedMonthlyAmount)
		: this(memberId, planId, AcademyUnit.DefaultHeadquartersId, startDate, endDate, agreedMonthlyAmount)
	{
	}

	public Enrollment(
		Guid memberId,
		Guid planId,
		Guid homeUnitId,
		DateOnly startDate,
		DateOnly endDate,
		decimal agreedMonthlyAmount)
	{
		MemberId = memberId;
		PlanId = planId;
		HomeUnitId = homeUnitId;
		StartDate = startDate;
		EndDate = endDate;
		AgreedMonthlyAmount = agreedMonthlyAmount;
		Status = EEnrollmentStatus.Active;
	}

	public Guid MemberId { get; private set; }
	public Guid PlanId { get; private set; }
	public Guid HomeUnitId { get; private set; }
	public DateOnly StartDate { get; private set; }
	public DateOnly EndDate { get; private set; }
	public decimal AgreedMonthlyAmount { get; private set; }
	public EEnrollmentStatus Status { get; private set; }
	public byte[] RowVersion { get; private set; } = [];
	public List<Installment> Installments { get; private set; } = [];

	public void Freeze()
	{
		if (Status != EEnrollmentStatus.Active)
			throw new DomainException("Apenas matrículas com status Ativo podem ser trancadas.");

		Status = EEnrollmentStatus.Frozen;
		UpdatedAt = DateTime.UtcNow;
	}

	public void Unfreeze()
	{
		if (Status != EEnrollmentStatus.Frozen)
			throw new DomainException("Apenas matrículas com status Trancado podem ser destrancadas.");

		Status = EEnrollmentStatus.Active;
		UpdatedAt = DateTime.UtcNow;
	}

	public void Close() { Status = EEnrollmentStatus.Closed; UpdatedAt = DateTime.UtcNow; }
	public void Cancel() { Status = EEnrollmentStatus.Canceled; UpdatedAt = DateTime.UtcNow; }
}

