using TraininApp.Domain.Common;
using TraininApp.Domain.Enums;

namespace TraininApp.Domain.Entities;


public sealed class Installment : BaseEntity
{
	private Installment() { }

	public Installment(
		Guid enrollmentId,
		int installmentNumber,
		DateOnly dueDate,
		decimal amount)
		: this(enrollmentId, AcademyUnit.DefaultHeadquartersId, installmentNumber, dueDate, amount, isCancellationFee: false)
	{
	}

	public Installment(
		Guid enrollmentId,
		Guid unitId,
		int installmentNumber,
		DateOnly dueDate,
		decimal amount,
		bool isCancellationFee = false)
	{
		EnrollmentId = enrollmentId;
		UnitId = unitId;
		InstallmentNumber = installmentNumber;
		DueDate = dueDate;
		Amount = amount;
		IsCancellationFee = isCancellationFee;
		Status = EInstallmentStatus.Pending;
	}

	public static Installment CreateCancellationFee(
		Guid enrollmentId,
		Guid unitId,
		int installmentNumber,
		DateOnly dueDate,
		decimal amount)
	{
		if (amount <= 0m)
			throw new DomainException("O valor da parcela de multa rescisória deve ser maior que zero.");

		return new Installment(
			enrollmentId: enrollmentId,
			unitId: unitId,
			installmentNumber: installmentNumber,
			dueDate: dueDate,
			amount: amount,
			isCancellationFee: true);
	}

	public Guid EnrollmentId { get; private set; }
	public Guid UnitId { get; private set; }
	public Enrollment Enrollment { get; private set; } = null!;
	public int InstallmentNumber { get; private set; }
	public DateOnly DueDate { get; private set; }
	public decimal Amount { get; private set; }
	public bool IsCancellationFee { get; private set; }
	public DateTime? PaymentDate { get; private set; }
	public EPaymentMethod? PaymentMethod { get; private set; }
	public EInstallmentStatus Status { get; private set; }
	public byte[] RowVersion { get; private set; } = [];

	public void Settle(EPaymentMethod paymentMethod)
		=> Settle(paymentMethod, DateTime.UtcNow);

	public void Settle(EPaymentMethod paymentMethod, DateTime paidAtUtc)
	{
		if (Status is EInstallmentStatus.Paid or EInstallmentStatus.Canceled)
			throw new DomainException("Apenas parcelas pendentes ou vencidas podem ser liquidadas.");

		if (Enrollment is not null &&
			Enrollment.Status is EEnrollmentStatus.Canceled or EEnrollmentStatus.Closed &&
			!IsCancellationFee)
		{
			throw new DomainException("Não é possível liquidar parcelas comuns de uma matrícula encerrada ou cancelada.");
		}

		Status = EInstallmentStatus.Paid;
		PaymentMethod = paymentMethod;
		PaymentDate = paidAtUtc;
		UpdatedAt = paidAtUtc;
	}

	public void Cancel()
	{
		if (Status == EInstallmentStatus.Pending)
		{
			Status = EInstallmentStatus.Canceled;
			UpdatedAt = DateTime.UtcNow;
		}
	}

	public void PostponeDueDate(int days)
	{
		if (days <= 0 || Status != EInstallmentStatus.Pending)
			return;

		DueDate = DueDate.AddDays(days);
		UpdatedAt = DateTime.UtcNow;
	}

	public bool MarkAsOverdue(DateOnly currentLocalDate, DateTime utcNow)
	{
		if (Status != EInstallmentStatus.Pending || DueDate >= currentLocalDate)
			return false;

		Status = EInstallmentStatus.Overdue;
		UpdatedAt = utcNow;
		return true;
	}
}