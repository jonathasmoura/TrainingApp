using TraininApp.Domain.Enums;

namespace TraininApp.API.Contracts.Installments
{
	public sealed record InstallmentDetailResponse(
	Guid Id,
	Guid EnrollmentId,
	Guid MemberId,
	string MemberName,
	Guid PlanId,
	string PlanName,
	Guid UnitId,
	string UnitName,
	int InstallmentNumber,
	DateOnly DueDate,
	decimal Amount,
	bool IsCancellationFee,
	DateTime? PaymentDate,
	EPaymentMethod? PaymentMethod,
	EInstallmentStatus Status);
}
