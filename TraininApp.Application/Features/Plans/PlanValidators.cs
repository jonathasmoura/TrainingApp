using FluentValidation;

namespace TraininApp.Application.Features.Plans;

public sealed class CreatePlanCommandValidator : AbstractValidator<CreatePlanCommand>
{
	public CreatePlanCommandValidator()
	{
		RuleFor(x => x.Name).NotEmpty().MaximumLength(100);
		RuleFor(x => x.MonthlyBaseAmount).GreaterThan(0);
		RuleFor(x => x.EnrollmentFee).GreaterThanOrEqualTo(0);
		RuleFor(x => x.DurationMonths).GreaterThan(0);
		RuleFor(x => x.DaysPerWeek).InclusiveBetween(1, 7);
	}
}

public sealed class UpdatePlanCommandValidator : AbstractValidator<UpdatePlanCommand>
{
	public UpdatePlanCommandValidator()
	{
		RuleFor(x => x.Name).NotEmpty().MaximumLength(100);
		RuleFor(x => x.MonthlyBaseAmount).GreaterThan(0);
		RuleFor(x => x.EnrollmentFee).GreaterThanOrEqualTo(0);
		RuleFor(x => x.DurationMonths).GreaterThan(0);
		RuleFor(x => x.DaysPerWeek).InclusiveBetween(1, 7);
	}
}
