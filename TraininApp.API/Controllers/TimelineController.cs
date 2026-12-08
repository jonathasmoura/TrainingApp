using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TraininApp.API.Contracts.Timeline;
using TraininApp.Application.Common;
using TraininApp.Application.Dtos;
using TraininApp.Application.Interfaces;

namespace TraininApp.API.Controllers;

[ApiController]
[Authorize]
[ApiExplorerSettings(GroupName = "timeline")]
[Route("api/timeline")]
public sealed class TimelineController(ITimelineService timelineService) : ControllerBase
{
	/// <summary>Consulta o histórico de atividades de um membro.</summary>
	[HttpGet("members/{memberId:guid}")]
	public async Task<IActionResult> GetMemberTimeline(
		Guid memberId,
		[FromQuery] DateTime? from,
		[FromQuery] DateTime? to,
		[FromQuery] string? type,
		[FromQuery] int page = 1,
		[FromQuery] int pageSize = 20,
		CancellationToken cancellationToken = default)
	{
		if (page < 1 || pageSize is < 1 or > 100)
			return Problem(detail: "page deve ser maior que zero e pageSize deve estar entre 1 e 100.", statusCode: StatusCodes.Status400BadRequest, title: "Parâmetros de paginação inválidos.");

		var items = await timelineService.GetMemberTimelineAsync(memberId, from, to, type, page, pageSize, cancellationToken);
		return Ok(ToResponse(items));
	}

	/// <summary>Consulta o histórico de atividades de um profissional.</summary>
	[HttpGet("professionals/{professionalId:guid}")]
	public async Task<IActionResult> GetProfessionalTimeline(
		Guid professionalId,
		[FromQuery] DateTime? from,
		[FromQuery] DateTime? to,
		[FromQuery] string? type,
		[FromQuery] int page = 1,
		[FromQuery] int pageSize = 20,
		CancellationToken cancellationToken = default)
	{
		if (page < 1 || pageSize is < 1 or > 100)
			return Problem(detail: "page deve ser maior que zero e pageSize deve estar entre 1 e 100.", statusCode: StatusCodes.Status400BadRequest, title: "Parâmetros de paginação inválidos.");

		var items = await timelineService.GetProfessionalTimelineAsync(professionalId, from, to, type, page, pageSize, cancellationToken);
		return Ok(ToResponse(items));
	}

	private static TimelineResponse ToResponse(PagedResult<TimelineEntryDto> result) =>
		new(result.Items.Select(item => new TimelineEntryResponse(
			item.Id,
			item.MemberId,
			item.ProfessionalId,
			item.EventType,
			item.Title,
			item.Description,
			item.OccurredAtUtc,
			item.RelatedEntityId,
			item.RelatedEntityType)).ToList(), result.Page, result.PageSize,
			result.TotalItems, result.TotalPages, result.HasNextPage, result.HasPreviousPage);
}
