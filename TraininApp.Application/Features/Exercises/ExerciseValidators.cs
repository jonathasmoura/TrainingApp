using FluentValidation;
using TraininApp.Domain.Enums;

namespace TraininApp.Application.Features.Exercises;

public sealed class CreateExerciseCommandValidator : AbstractValidator<CreateExerciseCommand>
{
	public CreateExerciseCommandValidator()
	{
		RuleFor(x => x.Name).NotEmpty().MaximumLength(100);
		RuleFor(x => x.PrimaryMuscleGroup).IsInEnum();
		RuleFor(x => x.Equipment).NotEmpty().MaximumLength(100);
		RuleFor(x => x.Difficulty).IsInEnum();
		RuleFor(x => x.VideoUrl).Must(BeValidVideoUrl).When(x => !string.IsNullOrWhiteSpace(x.VideoUrl));
	}

	private static bool BeValidVideoUrl(string? value) => value is not null && value.Length <= 500 && Uri.TryCreate(value.Trim(), UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
}

public sealed class UpdateExerciseCommandValidator : AbstractValidator<UpdateExerciseCommand>
{
	public UpdateExerciseCommandValidator()
	{
		RuleFor(x => x.Name).NotEmpty().MaximumLength(100);
		RuleFor(x => x.PrimaryMuscleGroup).IsInEnum();
		RuleFor(x => x.Equipment).NotEmpty().MaximumLength(100);
		RuleFor(x => x.Difficulty).IsInEnum();
		RuleFor(x => x.VideoUrl).Must(BeValidVideoUrl).When(x => !string.IsNullOrWhiteSpace(x.VideoUrl));
	}

	private static bool BeValidVideoUrl(string? value) => value is not null && value.Length <= 500 && Uri.TryCreate(value.Trim(), UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
}
