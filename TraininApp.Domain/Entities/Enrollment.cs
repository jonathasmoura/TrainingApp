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
	public DateOnly? FrozenAt { get; private set; }
	public decimal AgreedMonthlyAmount { get; private set; }
	public EEnrollmentStatus Status { get; private set; }
	public byte[] RowVersion { get; private set; } = [];
	public List<Installment> Installments { get; private set; } = [];

	public void Freeze(DateOnly frozenAt)
	{
		if (Status != EEnrollmentStatus.Active)
			throw new DomainException("Apenas matrículas com status Ativo podem ser trancadas.");

		if (frozenAt < StartDate)
			throw new DomainException("Não é possível trancar uma matrícula antes da sua data de início.");

		if (frozenAt > EndDate)
			throw new DomainException("Não é possível trancar uma matrícula após a data de término.");

		Status = EEnrollmentStatus.Frozen;
		FrozenAt = frozenAt;
		UpdatedAt = DateTime.UtcNow;
	}

	public void Unfreeze(DateOnly todayLocal)
	{
		if (Status != EEnrollmentStatus.Frozen)
			throw new DomainException("Apenas matrículas com status Trancado podem ser destrancadas.");

		if (FrozenAt.HasValue)
		{
			var frozenDate = FrozenAt.Value;
			var frozenDays = Math.Max(0, todayLocal.DayNumber - frozenDate.DayNumber);

			// Destrancamento no mesmo dia (frozenDays == 0) não desloca EndDate nem vencimentos de parcelas.
			if (frozenDays > 0)
			{
				EndDate = EndDate.AddDays(frozenDays);

				foreach (var installment in Installments.Where(i => i.Status == EInstallmentStatus.Pending && i.DueDate >= frozenDate))
				{
					installment.PostponeDueDate(frozenDays);
				}
			}
		}

		FrozenAt = null;
		Status = EEnrollmentStatus.Active;
		UpdatedAt = DateTime.UtcNow;
	}

	public void Close()
	{
		if (Status != EEnrollmentStatus.Active)
			throw new DomainException("Apenas matrículas com status Ativo podem ser encerradas.");

		Status = EEnrollmentStatus.Closed;
		UpdatedAt = DateTime.UtcNow;
	}

	/// <summary>
	/// Encerra deterministicamente uma matrícula ativa caso sua data de término seja anterior à data local da unidade.
	/// Fechar a matrícula não cancela nem altera parcelas abertas (Installments); obrigações financeiras seguem o fluxo normal.
	/// </summary>
	public bool CloseIfExpired(DateOnly currentLocalDate, DateTime utcNow)
	{
		if (Status != EEnrollmentStatus.Active || EndDate >= currentLocalDate)
			return false;

		Status = EEnrollmentStatus.Closed;
		UpdatedAt = utcNow;
		return true;
	}

	public void Cancel()
	{
		if (Status is not (EEnrollmentStatus.Active or EEnrollmentStatus.Frozen))
			throw new DomainException("Apenas matrículas ativas ou trancadas podem ser canceladas.");

		FrozenAt = null;
		Status = EEnrollmentStatus.Canceled;
		UpdatedAt = DateTime.UtcNow;
	}

	public bool ChangeHomeUnit(Guid newHomeUnitId, DateTime utcNow)
	{
		if (newHomeUnitId == Guid.Empty)
			throw new DomainException("A unidade de destino é obrigatória.");

		if (Status is not (EEnrollmentStatus.Active or EEnrollmentStatus.Pending))
			throw new DomainException("Apenas matrículas ativas ou pendentes permitem transferência de unidade de origem.");

		if (HomeUnitId == newHomeUnitId)
			return false;

		HomeUnitId = newHomeUnitId;
		UpdatedAt = utcNow.Kind == DateTimeKind.Utc
			? utcNow
			: DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
		return true;
	}
}

