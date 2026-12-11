using TraininApp.Application.Interfaces;
using TraininApp.Domain.Entities;
using TraininApp.Infrastructure.Persistence;

namespace TraininApp.Infrastructure.Repositories;

public sealed class WorkoutPlanRepository(AcademyDbContext db) : Repository<WorkoutPlan>(db), IWorkoutPlanRepository;
