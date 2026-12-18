using FluentValidation;
using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;

namespace TraininApp.Application.Features.WorkoutPlans;

public sealed class CreateWorkoutPlanCommandValidator : AbstractValidator<CreateWorkoutPlanCommand>
{
	public CreateWorkoutPlanCommandValidator()
	{
		RuleFor(x => x.MemberId).NotEmpty();
		RuleFor(x => x.ProfessionalId).NotEmpty();
		RuleFor(x => x.Goal).NotEmpty().MaximumLength(200);
		RuleFor(x => x.Notes).MaximumLength(1000).When(x => x.Notes is not null);
		RuleFor(x => x.ExpirationDate).GreaterThanOrEqualTo(x => x.StartDate);
		RuleFor(x => x.Items).NotEmpty();
		RuleForEach(x => x.Items).ChildRules(item =>
		{
			item.RuleFor(i => i.ExerciseId).NotEmpty();
			item.RuleFor(i => i.Split).NotEmpty().MaximumLength(30);
			item.RuleFor(i => i.Order).GreaterThanOrEqualTo(1);
			item.RuleFor(i => i.Sets).InclusiveBetween(1, 20);
			item.RuleFor(i => i.Repetitions).InclusiveBetween(1, 200);
			item.RuleFor(i => i.Weight).GreaterThanOrEqualTo(0).When(i => i.Weight.HasValue);
			item.RuleFor(i => i.RestSeconds).InclusiveBetween(0, 600);
			item.RuleFor(i => i.Notes).MaximumLength(300).When(i => i.Notes is not null);
		});
	}
}