using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;
using TraininApp.Application.Interfaces;

namespace TraininApp.Application.Features.Enrollments;

public sealed class GetEnrollmentByIdHandler(IEnrollmentRepository repository)
	: IQueryHandler<GetEnrollmentByIdQuery, Result<EnrollmentDto>>
{
	public async Task<Result<EnrollmentDto>> Handle(GetEnrollmentByIdQuery query, CancellationToken cancellationToken)
	{
		var enrollment = await repository.GetDetailsByIdAsync(query.Id, cancellationToken);
		return enrollment is null
			? Result<EnrollmentDto>.Failure("Enrollment.NotFound", "Matrícula não encontrada.")
			: Result<EnrollmentDto>.Success(enrollment);
	}
}