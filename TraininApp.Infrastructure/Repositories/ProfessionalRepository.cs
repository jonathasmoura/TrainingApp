using Microsoft.EntityFrameworkCore;
using TraininApp.Application.Interfaces;
using TraininApp.Domain.Entities;
using TraininApp.Infrastructure.Persistence;

namespace TraininApp.Infrastructure.Repositories;

public sealed class ProfessionalRepository(AcademyDbContext db) : Repository<Professional>(db), IProfessionalRepository
{
	public async Task<IReadOnlyList<Professional>> ListAsync(CancellationToken cancellationToken = default) => await db.Professionals.Where(x => x.Active).AsNoTracking().ToListAsync(cancellationToken);
}
