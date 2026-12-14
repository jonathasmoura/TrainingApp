using System.ComponentModel.DataAnnotations;

namespace TraininApp.API.Contracts.Enrollments;

public sealed record CreateEnrollmentRequest(
	Guid MemberId,
	Guid PlanId,
	Guid? HomeUnitId = null,
	DateOnly? StartDate = null);
