using System;
using System.Collections.Generic;
using System.Text;

namespace TraininApp.Domain.ValueObjects
{
	public sealed record WorkoutItemInput(
	Guid ExerciseId,
	string Split,
	int Order,
	int Sets,
	int Repetitions,
	decimal? Weight,
	int RestSeconds,
	string? Notes = null);
}
