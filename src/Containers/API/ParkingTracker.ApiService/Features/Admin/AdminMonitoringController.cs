using Microsoft.AspNetCore.Mvc;
using ParkingTracker.Backend.Application.Features.Administration.Queries.GetAlerts;
using ParkingTracker.Backend.Application.Features.Administration.Queries.GetSourceHealth;
using ParkingTracker.Backend.Application.Features.Availability.Queries.GetAvailabilityTotals;
using ParkingTracker.Contracts.Features.Admin;
using ParkingTracker.Contracts.Features.Admin.AvailabilityTotals;
using Pivot.Framework.Application.Abstractions.Messaging;

namespace ParkingTracker.ApiService.Features.Admin;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The admin endpoints that watch the pipeline (architecture 5.5): how each upstream service behaved over the last days
///              and the open problems an admin should act on, and the region-wide daily totals of spot availability (ADR-0045), never per
///              segment. Read only.
/// </summary>
[Tags("Admin")]
public sealed class AdminMonitoringController : AdminController
{
	#region Constants
	/// <summary>
	/// The number of days the source health looks back when the caller names none.
	/// </summary>
	public const int DefaultHealthDays = 30;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="AdminMonitoringController"/> class.
	/// </summary>
	/// <param name="sender">Sends the queries to their handlers.</param>
	public AdminMonitoringController(ISender sender)
		: base(sender)
	{
	}
	#endregion

	#region Endpoints
	/// <summary>
	/// Reads the behaviour of the upstream services.
	/// </summary>
	/// <param name="days">The number of days to look back.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>200 with one entry per source, 400 for a period outside 1 to 90 days, 401, 403, 429.</returns>
	[HttpGet("sources/health")]
	[EndpointName("getSourceHealth")]
	[EndpointSummary("Get the health of the upstream services")]
	[EndpointDescription("Returns, for each source with a fetch in the last days (default 30, from 1 to 90), the number of fetches, the share that got an answer from upstream (successRate, from 0 to 1) and the median duration in milliseconds, computed from the fetches of the refresh runs. Admins only. Limited per account: 60 requests per minute with a burst of 20.")]
	[ProducesResponseType<SourceHealthReportResponse>(StatusCodes.Status200OK, "application/json")]
	[ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
	public async Task<IActionResult> GetSourceHealth([FromQuery(Name = "days")] int days = DefaultHealthDays, CancellationToken cancellationToken = default)
	{
		var result = await Sender.Send(new GetSourceHealthQuery(days), cancellationToken).ConfigureAwait(false);
		return result.IsFailure ? HandleFailure(result) : Ok(new SourceHealthReportResponse(days, result.Value.Select(AdminMapper.ToResponse).ToList()));
	}

	/// <summary>
	/// Reads the region-wide daily totals of spot availability.
	/// </summary>
	/// <param name="days">The number of days to look back.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>200 with one entry per day that has a total, newest first; 400 for a period outside 1 to 30 days; 401, 403, 429.</returns>
	[HttpGet("availability/totals")]
	[EndpointName("getAvailabilityTotals")]
	[EndpointSummary("Get the daily totals of spot availability")]
	[EndpointDescription("Returns, for each of the last days (default 30, from 1 to 30, the days the totals are kept), the events the server received, the events it counted and the segments it published as available, for the whole region and the Brussels day. There is never a figure per segment, area or account. Admins only. Limited per account: 60 requests per minute with a burst of 20.")]
	[ProducesResponseType<AvailabilityTotalsResponse>(StatusCodes.Status200OK, "application/json")]
	[ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
	public async Task<IActionResult> GetAvailabilityTotals([FromQuery(Name = "days")] int days = GetAvailabilityTotalsQueryValidator.MaximumDays, CancellationToken cancellationToken = default)
	{
		var result = await Sender.Send(new GetAvailabilityTotalsQuery(days), cancellationToken).ConfigureAwait(false);
		return result.IsFailure ? HandleFailure(result) : Ok(new AvailabilityTotalsResponse(days, result.Value.Select(AdminMapper.ToResponse).ToList()));
	}

	/// <summary>
	/// Lists the open problems of the pipeline.
	/// </summary>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>200 with the alerts, empty when nothing is wrong; 401, 403, 429.</returns>
	[HttpGet("alerts")]
	[EndpointName("listAlerts")]
	[EndpointSummary("List the open alerts")]
	[EndpointDescription("Returns the open problems: the sources of an area that are not Fresh, the latest failed refresh run of each area and job in the last 45 days with no later success, and the rejected snapshots that wait for an approval or a discard. Admins only. Limited per account: 60 requests per minute with a burst of 20.")]
	[ProducesResponseType<AdminAlertsResponse>(StatusCodes.Status200OK, "application/json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
	public async Task<IActionResult> ListAlerts(CancellationToken cancellationToken)
	{
		var result = await Sender.Send(new GetAlertsQuery(), cancellationToken).ConfigureAwait(false);
		return result.IsFailure ? HandleFailure(result) : Ok(new AdminAlertsResponse(result.Value.Select(AdminMapper.ToResponse).ToList()));
	}
	#endregion
}
