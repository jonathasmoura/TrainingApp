using TraininApp.Application.Abstractions;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;
using TraininApp.Application.Interfaces;
using TraininApp.Domain.Entities;

namespace TraininApp.Application.Features.Exercises;

public sealed class ListExercisesHandler(IExerciseRepository repository) : IQueryHandler<ListExercisesQuery, PagedResult<ExerciseDto>>
{
	public async Task<PagedResult<ExerciseDto>> Handle(ListExercisesQuery query, CancellationToken cancellationToken)
	{
		var result = await repository.ListPagedAsync(query.Page, query.PageSize, query.Active, query.MuscleGroup, query.Difficulty, query.Search, cancellationToken);
		return new PagedResult<ExerciseDto>(result.Items.Select(CreateExerciseHandler.ToDto).ToList(), result.Page, result.PageSize, result.TotalItems);
	}
}
