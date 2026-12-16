using Microsoft.EntityFrameworkCore;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;
using TraininApp.Application.Interfaces;
using TraininApp.Domain.Entities;
using TraininApp.Domain.Enums;
using TraininApp.Infrastructure.Persistence;

namespace TraininApp.Infrastructure.Repositories;

public sealed class InstallmentReadRepository(AcademyDbContext db) : IInstallmentReadRepository
{
	public Task<InstallmentDetailDto?> GetDetailByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
		ProjectToDetail(db.Installments.AsNoTracking())
			.SingleOrDefaultAsync(x => x.Id == id, cancellationToken);

	public async Task<PagedResult<InstallmentDetailDto>> ListAsync(
		int page,
		int pageSize,
		Guid? enrollmentId,
		Guid? memberId,
		Guid? unitId,
		EInstallmentStatus? status,
		DateOnly? dueDateFrom,
		DateOnly? dueDateTo,
		CancellationToken cancellationToken = default)
	{
		var query = db.Installments.AsNoTracking();

		if (enrollmentId.HasValue)
			query = query.Where(x => x.EnrollmentId == enrollmentId.Value);

		if (memberId.HasValue)
			query = query.Where(x => x.Enrollment.MemberId == memberId.Value);

		if (unitId.HasValue)
			query = query.Where(x => x.UnitId == unitId.Value);

		if (status.HasValue)
			query = query.Where(x => x.Status == status.Value);

		if (dueDateFrom.HasValue)
			query = query.Where(x => x.DueDate >= dueDateFrom.Value);

		if (dueDateTo.HasValue)
			query = query.Where(x => x.DueDate <= dueDateTo.Value);

		var totalItems = await query.CountAsync(cancellationToken);

		var items = await ProjectToDetail(
				query
					.OrderBy(x => x.DueDate)
					.ThenBy(x => x.InstallmentNumber)
					.ThenBy(x => x.Id)
					.Skip((page - 1) * pageSize)
					.Take(pageSize))
			.ToListAsync(cancellationToken);

		return new PagedResult<InstallmentDetailDto>(items, page, pageSize, totalItems);
	}

	private IQueryable<InstallmentDetailDto> ProjectToDetail(IQueryable<Installment> query) =>
		from installment in query
		join member in db.Members.AsNoTracking() on installment.Enrollment.MemberId equals member.Id
		join plan in db.Plans.AsNoTracking() on installment.Enrollment.PlanId equals plan.Id
		join unit in db.AcademyUnits.AsNoTracking() on installment.UnitId equals unit.Id
		select new InstallmentDetailDto(
			installment.Id,
			installment.EnrollmentId,
			member.Id,
			member.Name,
			plan.Id,
			plan.Name,
			unit.Id,
			unit.Name,
			installment.InstallmentNumber,
			installment.DueDate,
			installment.Amount,
			installment.IsCancellationFee,
			installment.PaymentDate,
			installment.PaymentMethod,
			installment.Status);
}