using System.ComponentModel.DataAnnotations;

namespace TraininApp.API.Contracts.Plans;

public sealed record UpdatePlanRequest
{
	[Required, StringLength(100)]
	public string Name { get; init; } = string.Empty;
	[Range(0, double.MaxValue)]
	public decimal MonthlyBaseAmount { get; init; }
	[Range(0, double.MaxValue)]
	public decimal EnrollmentFee { get; init; }
	[Range(1, int.MaxValue)]
	public int DurationMonths { get; init; }
	[Range(1, 7)]
	public int DaysPerWeek { get; init; }
}
