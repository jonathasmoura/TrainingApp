using TraininApp.Domain.Entities;

namespace TraininApp.Application.Interfaces;

public interface IReadOnlyAcademyContext
{
	IQueryable<AcademyUnit> AcademyUnits { get; }
	IQueryable<Member> Members { get; }
	IQueryable<Professional> Professionals { get; }
	IQueryable<Exercise> Exercises { get; }
	IQueryable<Plan> Plans { get; }
	IQueryable<Enrollment> Enrollments { get; }
	IQueryable<WorkoutPlan> WorkoutPlans { get; }
	IQueryable<WorkoutItem> WorkoutItems { get; }
}

