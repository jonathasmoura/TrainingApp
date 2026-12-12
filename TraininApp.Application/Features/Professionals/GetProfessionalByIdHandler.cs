using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;
using TraininApp.Application.Interfaces;

namespace TraininApp.Application.Features.Professionals;

public sealed class GetProfessionalByIdHandler(IProfessionalRepository repository) : IQueryHandler<GetProfessionalByIdQuery, Result<ProfessionalDto>>
{
	public async Task<Result<ProfessionalDto>> Handle(GetProfessionalByIdQuery query, CancellationToken cancellationToken)
	{
		var professional = await repository.GetByIdAsync(query.Id, cancellationToken);
		return professional is null ? Result<ProfessionalDto>.Failure("Professional.NotFound", "Professional not found.") : Result<ProfessionalDto>.Success(CreateProfessionalHandler.ToDto(professional));
	}
}
