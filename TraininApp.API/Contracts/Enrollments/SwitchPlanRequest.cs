using System.ComponentModel.DataAnnotations;

namespace TraininApp.API.Contracts.Enrollments;

public sealed record SwitchPlanRequest(
	Guid NewPlanId,
	DateOnly? StartDate = null,
	bool WaiveEnrollmentFee = true);
