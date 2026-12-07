using Microsoft.EntityFrameworkCore;
using TraininApp.Application.Interfaces;
using TraininApp.Domain.Entities;
using TraininApp.Infrastructure.Persistence;

namespace TraininApp.Infrastructure.Repositories;

public sealed class MemberRepository(AcademyDbContext db) : Repository<Member>(db), IMemberRepository
{
	public async Task<IReadOnlyList<Member>> ListAsync(CancellationToken cancellationToken = default) => await db.Members.Where(x => x.Active).AsNoTracking().ToListAsync(cancellationToken);
}
