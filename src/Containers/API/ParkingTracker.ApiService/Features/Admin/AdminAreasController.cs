using Microsoft.AspNetCore.Mvc;
using ParkingTracker.ApiService.Resources;
using ParkingTracker.Backend.Application.Features.Administration.Commands.ChangeAreaSchedule;
using ParkingTracker.Backend.Application.Features.Administration.Commands.RequestRefresh;
using ParkingTracker.Backend.Application.Features.Administration.Queries.GetAdminAreas;
using ParkingTracker.Contracts.Features.Admin;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Refresh;
using Pivot.Framework.Application.Abstractions.Messaging;
using Pivot.Framework.Authentication.Models;

namespace ParkingTracker.ApiService.Features.Admin;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The admin endpoints of the coverage areas (architecture 5.5): the overview of the areas with their schedules and the
///              freshness of their sources, the change of a schedule and the request to run a refresh job now. A change and a request
///              only write the area and its event; the jobs host reacts to the event, so the answer to a request is 202 and the run
///              shows up in the run list.
/// </summary>
[Tags("Admin")]
public sealed class AdminAreasController : AdminController
{
	#region Fields
	/// <summary>
	/// The signed-in admin of the request.
	/// </summary>
	private readonly ICurrentUser currentUser;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="AdminAreasController"/> class.
	/// </summary>
	/// <param name="sender">Sends the queries and commands to their handlers.</param>
	/// <param name="currentUser">The signed-in admin of the request.</param>
	public AdminAreasController(ISender sender, ICurrentUser currentUser)
		: base(sender)
	{
		ArgumentNullException.ThrowIfNull(currentUser);
		this.currentUser = currentUser;
	}
	#endregion

	#region Endpoints
	/// <summary>
	/// Lists the areas with their schedules and the freshness of their sources.
	/// </summary>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>200 with the areas, 401 without a valid access token, 403 for a caller who is not an admin, 429 beyond the limit.</returns>
	[HttpGet("areas")]
	[EndpointName("listAdminAreas")]
	[EndpointSummary("List the coverage areas")]
	[EndpointDescription("Returns every coverage area with the cron schedule and the enabled flag of each of its refresh jobs and the freshness of each source it publishes (Fresh, Stale, Failing or Missing). Admins only. Limited per account: 60 requests per minute with a burst of 20.")]
	[ProducesResponseType<AdminAreasResponse>(StatusCodes.Status200OK, "application/json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
	public async Task<IActionResult> List(CancellationToken cancellationToken)
	{
		var result = await Sender.Send(new GetAdminAreasQuery(), cancellationToken).ConfigureAwait(false);
		return result.IsFailure ? HandleFailure(result) : Ok(new AdminAreasResponse(result.Value.Select(AdminMapper.ToResponse).ToList()));
	}

	/// <summary>
	/// Changes the schedule of one refresh job of an area.
	/// </summary>
	/// <param name="code">The code of the area.</param>
	/// <param name="job">The refresh job.</param>
	/// <param name="request">The new schedule.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>204 when the schedule is set, also when it already was; 400, 401, 403, 404 for an unknown area, 409 for a save that lost a race, 429.</returns>
	[HttpPut("areas/{code}/schedules/{job}")]
	[EndpointName("changeAreaSchedule")]
	[EndpointSummary("Change the schedule of a job")]
	[EndpointDescription("Sets the cron expression (five or six fields, read in Europe/Brussels time) and the enabled flag of one refresh job of an area. A disabled job still runs when an admin requests it. Setting what is already set changes nothing. The jobs host registers the new schedule within seconds. 400 for a cron expression of the wrong shape or a job the area does not run, 404 for an unknown area. Admins only. Limited per account: 60 requests per minute with a burst of 20.")]
	[ProducesResponseType(StatusCodes.Status204NoContent)]
	[ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
	public async Task<IActionResult> ChangeSchedule(string code, RefreshJob job, [FromBody] ChangeScheduleRequest request, CancellationToken cancellationToken)
	{
		var result = await Sender.Send(new ChangeAreaScheduleCommand(code, job, request.Cron, request.Enabled), cancellationToken).ConfigureAwait(false);
		return result.IsFailure ? HandleFailure(result) : NoContent();
	}

	/// <summary>
	/// Requests that a refresh job of an area runs now.
	/// </summary>
	/// <param name="code">The code of the area.</param>
	/// <param name="request">The request identifier and the job.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>202 with the location of the run list, also for a repeat of a request already accepted; 400, 401, 403, 404 for an unknown area, 409, 429.</returns>
	[HttpPost("areas/{code}/refresh-requests")]
	[EndpointName("requestAreaRefresh")]
	[EndpointSummary("Run a refresh job now")]
	[EndpointDescription("Asks for one refresh job of an area to run now, whatever its schedule. The caller chooses requestId; a repeat of the same requestId answers 202 again and starts nothing a second time, so a retry after a lost answer is safe. The run starts when the jobs host drains the request, usually within seconds: the Location header is the run list of the area, where the run appears with the trigger Manual. 400 for a job the area does not run, 404 for an unknown area. Admins only. Limited per account: 60 requests per minute with a burst of 20.")]
	[ProducesResponseType(StatusCodes.Status202Accepted)]
	[ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
	public async Task<IActionResult> RequestRefresh(string code, [FromBody] RequestRefreshRequest request, CancellationToken cancellationToken)
	{
		if (!Enum.TryParse<RefreshJob>(request.Job, ignoreCase: true, out var job) || !Enum.IsDefined(job))
		{
			ModelState.AddModelError(nameof(RequestRefreshRequest.Job), ProblemTexts.RefreshJobInvalid);
			return ValidationProblem(ModelState);
		}

		if (currentUser.UserId is not { } accountId)
		{
			return Unauthorized();
		}

		var result = await Sender.Send(new RequestRefreshCommand(accountId, request.RequestId, code, job), cancellationToken).ConfigureAwait(false);
		if (result.IsFailure)
		{
			return HandleFailure(result);
		}

		return Accepted(new Uri($"/api/v1/admin/refresh-runs?area={Uri.EscapeDataString(code)}", UriKind.Relative));
	}
	#endregion
}
