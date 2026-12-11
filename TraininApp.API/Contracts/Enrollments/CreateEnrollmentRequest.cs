using System.ComponentModel.DataAnnotations;

namespace TraininApp.API.Contracts.Enrollments;

public sealed record CreateEnrollmentRequest
{
	[Required]
	public Guid MemberId { get; init; }

	[Required]
	public Guid PlanId { get; init; }

	[Required]
	public DateOnly StartDate { get; init; }
}
