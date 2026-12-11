using Microsoft.EntityFrameworkCore;
using TraininApp.Application.Interfaces;
using TraininApp.Domain.Entities;
using TraininApp.Infrastructure.Persistence;

namespace TraininApp.Infrastructure.Repositories;

public sealed class EnrollmentRepository(AcademyDbContext db) : Repository<Enrollment>(db), IEnrollmentRepository
{
	public Task<Enrollment?> GetWithInstallmentsAsync(Guid id, CancellationToken cancellationToken = default) => db.Enrollments.Include(x => x.Installments).SingleOrDefaultAsync(x => x.Id == id, cancellationToken);
}
