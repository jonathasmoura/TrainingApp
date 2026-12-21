using Microsoft.EntityFrameworkCore;
using TraininApp.Application.Interfaces;
using TraininApp.Infrastructure.Persistence;

namespace TraininApp.Infrastructure.Repositories;

public class Repository<T>(AcademyDbContext db) : IRepository<T> where T : class
{
	protected AcademyDbContext Db { get; } = db;

	public Task<T?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
		Db.Set<T>().FindAsync([id], cancellationToken).AsTask();

	public void Add(T entity) => Db.Set<T>().Add(entity);

	public void Update(T entity) => Db.Set<T>().Update(entity);
}
