namespace TraininApp.API.Contracts.Plans;

public sealed record PlanResponse(
	Guid Id,
	string Name,
	decimal MonthlyBaseAmount,
	decimal EnrollmentFee,
	int DurationMonths,
	int DaysPerWeek,
	bool Active);
