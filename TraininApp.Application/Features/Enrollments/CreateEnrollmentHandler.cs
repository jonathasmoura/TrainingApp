using Microsoft.EntityFrameworkCore;
using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;
using TraininApp.Application.Interfaces;
using TraininApp.Domain.Common;
using TraininApp.Domain.Interfaces;

namespace TraininApp.Application.Features.Enrollments;

public sealed class CreateEnrollmentHandler(
	IMemberRepository memberRepository,
	IPlanRepository planRepository,
	IAcademyUnitRepository unitRepository,
	IEnrollmentRepository enrollmentRepository,
	ITimelineService timelineService,
	IUnitOfWork unitOfWork,
	IEnrollmentDomainService enrollmentDomainService,
	IAcademyUnitConcurrencyService concurrencyService) : ICommandHandler<CreateEnrollmentCommand, Result<EnrollmentDto>>
{
	public async Task<Result<EnrollmentDto>> Handle(CreateEnrollmentCommand command, CancellationToken cancellationToken)
	{
		var initialMember = await memberRepository.GetByIdIncludingInactiveAsync(command.MemberId, cancellationToken);
		if (initialMember is null)
			return Result<EnrollmentDto>.Failure("Member.NotFound", "Membro não encontrado.");

		var plan = await planRepository.GetByIdIncludingInactiveAsync(command.PlanId, cancellationToken);
		if (plan is null)
			return Result<EnrollmentDto>.Failure("Plan.NotFound", "Plano não encontrado.");

		var targetUnitId = command.HomeUnitId ?? initialMember.HomeUnitId;

		return await concurrencyService.ExecuteWithUnitLocksAsync(
			[targetUnitId],
			async ct =>
			{
				var member = await memberRepository.GetByIdIncludingInactiveAsync(command.MemberId, ct);
				if (member is null)
					return Result<EnrollmentDto>.Failure("Member.NotFound", "Membro não encontrado.");

				var unit = await unitRepository.GetByIdIncludingInactiveAsync(targetUnitId, ct);
				if (unit is null)
					return Result<EnrollmentDto>.Failure("AcademyUnit.NotFound", "Unidade acadêmica não encontrada.");

				var hasOngoing = await enrollmentRepository.HasOngoingEnrollmentAsync(member.Id, ct);
				var today = DateOnly.FromDateTime(DateTime.UtcNow);
				var startDate = command.StartDate ?? today;

				if (startDate < today)
					return Result<EnrollmentDto>.Failure("Enrollment.InvalidStartDate", "A data de início não pode ser no passado.");

				try
				{
					var enrollment = enrollmentDomainService.CreateEnrollment(
						member: member,
						plan: plan,
						unit: unit,
						startDate: startDate,
						hasOngoingEnrollment: hasOngoing,
						today: today);

					enrollmentRepository.Add(enrollment);
					await timelineService.AddEnrollmentCreatedAsync(member.Id, enrollment.Id, ct);
					await unitOfWork.SaveChangesAsync(ct);

					var dto = new EnrollmentDto(
						Id: enrollment.Id,
						MemberId: member.Id,
						MemberName: member.Name,
						PlanId: plan.Id,
						PlanName: plan.Name,
						HomeUnitId: unit.Id,
						HomeUnitName: unit.Name,
						StartDate: enrollment.StartDate,
						EndDate: enrollment.EndDate,
						AgreedMonthlyAmount: enrollment.AgreedMonthlyAmount,
						Status: enrollment.Status,
						Installments: enrollment.Installments
							.OrderBy(i => i.InstallmentNumber)
							.Select(i => new InstallmentDto(
								i.Id,
								i.UnitId,
								i.InstallmentNumber,
								i.DueDate,
								i.Amount,
								i.IsCancellationFee,
								i.PaymentDate,
								i.PaymentMethod,
								i.Status))
							.ToList());

					return Result<EnrollmentDto>.Success(dto);
				}
				catch (DomainException ex)
				{
					return Result<EnrollmentDto>.Failure("Enrollment.BusinessRuleViolation", ex.Message);
				}
				catch (DbUpdateException ex) when (IsUniqueConstraintViolation(ex))
				{
					return Result<EnrollmentDto>.Failure("Enrollment.AlreadyActive", "O membro já possui uma matrícula ativa ou trancada.");
				}
			},
			cancellationToken);
	}

	private static bool IsUniqueConstraintViolation(DbUpdateException ex)
	{
		var message = ex.InnerException?.Message ?? ex.Message;
		return message.Contains("IX_Enrollments_MemberId", StringComparison.OrdinalIgnoreCase)
			|| message.Contains("2601", StringComparison.Ordinal)
			|| message.Contains("2627", StringComparison.Ordinal);
	}
}

