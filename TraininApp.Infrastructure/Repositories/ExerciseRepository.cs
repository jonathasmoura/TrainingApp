using Microsoft.EntityFrameworkCore;
using TraininApp.Application.Interfaces;
using TraininApp.Domain.Entities;
using TraininApp.Infrastructure.Persistence;

namespace TraininApp.Infrastructure.Repositories;

public sealed class ExerciseRepository(AcademyDbContext db) : Repository<Exercise>(db), IExerciseRepository
{
	public async Task<IReadOnlyList<Exercise>> ListAsync(CancellationToken cancellationToken = default) => await db.Exercises.Where(x => x.Active).AsNoTracking().ToListAsync(cancellationToken);
}
