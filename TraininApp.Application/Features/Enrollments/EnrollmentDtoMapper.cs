using System;
using System.Collections.Generic;
using System.Text;
using TraininApp.Application.Dtos;
using TraininApp.Domain.Entities;

namespace TraininApp.Application.Features.Enrollments
{
	internal static class EnrollmentDtoMapper
	{
		public static EnrollmentDto ToDto(Enrollment enrollment, Member member, Plan plan, AcademyUnit unit) => new(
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
	}
}
