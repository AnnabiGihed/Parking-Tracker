using Microsoft.AspNetCore.Mvc;
using ParkingTracker.Backend.Application.Features.Administration.Queries.GetRefreshRun;
using ParkingTracker.Backend.Application.Features.Administration.Queries.ListRefreshRuns;
using ParkingTracker.Contracts.Features.Admin;
using ParkingTracker.Domain.Features.RefreshRuns.ValueObjects.Runs;
using Pivot.Framework.Application.Abstractions.Messaging;

namespace ParkingTracker.ApiService.Features.Admin;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The admin endpoints of the refresh runs (architecture 5.5): the paged history, newest first, narrowed by area, status
///              and period, and one run with the step of each source it fetched. Read only; the runs are written by the jobs host.
/// </summary>
[Tags("Admin")]
public sealed class AdminRefreshRunsController : AdminController
{
	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="AdminRefreshRunsController"/> class.
	/// </summary>
	/// <param name="sender">Sends the queries to their handlers.</param>
	public AdminRefreshRunsController(ISender sender)
		: base(sender)
	{
	}
	#endregion

	#region Endpoints
	/// <summary>
	/// Lists one page of the refresh runs.
	/// </summary>
	/// <param name="area">The code of the area to narrow to.</param>
	/// <param name="status">The status to narrow to.</param>
	/// <param name="from">The earliest start, inclusive.</param>
	/// <param name="to">The latest start, exclusive.</param>
	/// <param name="page">The number of the page, from 1.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>200 with the page, 400 for a filter that is not valid, 401, 403, 429.</returns>
	[HttpGet("refresh-runs")]
	[EndpointName("listRefreshRuns")]
	[EndpointSummary("List the refresh runs")]
	[EndpointDescription("Returns one page of 50 refresh runs, newest first, narrowed by the optional query values area (an area code), status (Running, Succeeded, Failed or Abandoned), from (inclusive) and to (exclusive), both ISO 8601 moments of the start of the run, and page (from 1, default 1). Admins only. Limited per account: 60 requests per minute with a burst of 20.")]
	[ProducesResponseType<RefreshRunsResponse>(StatusCodes.Status200OK, "application/json")]
	[ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
	public async Task<IActionResult> List(
		[FromQuery(Name = "area")] string? area,
		[FromQuery(Name = "status")] RunStatus? status,
		[FromQuery(Name = "from")] DateTimeOffset? from,
		[FromQuery(Name = "to")] DateTimeOffset? to,
		[FromQuery(Name = "page")] int page = 1,
		CancellationToken cancellationToken = default)
	{
		var result = await Sender.Send(new ListRefreshRunsQuery(area, status, from, to, page), cancellationToken).ConfigureAwait(false);
		if (result.IsFailure)
		{
			return HandleFailure(result);
		}

		var answer = result.Value;
		return Ok(new RefreshRunsResponse(answer.Items.Select(AdminMapper.ToResponse).ToList(), answer.Page, answer.PageSize, answer.Total));
	}

	/// <summary>
	/// Reads one refresh run with its fetches.
	/// </summary>
	/// <param name="id">The identifier of the run.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>200 with the run, 401, 403, 404 for an unknown run, 429.</returns>
	[HttpGet("refresh-runs/{id:guid}")]
	[EndpointName("getRefreshRun")]
	[EndpointSummary("Get one refresh run")]
	[EndpointDescription("Returns the run with the step of each source it fetched: outcome, requests, rows, bytes, duration, the failure and the snapshot. 404 for an unknown run. Admins only. Limited per account: 60 requests per minute with a burst of 20.")]
	[ProducesResponseType<RefreshRunDetailResponse>(StatusCodes.Status200OK, "application/json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
	public async Task<IActionResult> Get(Guid id, CancellationToken cancellationToken)
	{
		var result = await Sender.Send(new GetRefreshRunQuery(id), cancellationToken).ConfigureAwait(false);
		return result.IsFailure ? HandleFailure(result) : Ok(AdminMapper.ToResponse(result.Value));
	}
	#endregion
}
