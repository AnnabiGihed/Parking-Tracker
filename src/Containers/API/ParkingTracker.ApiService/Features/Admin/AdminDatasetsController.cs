using Microsoft.AspNetCore.Mvc;
using ParkingTracker.Backend.Application.Features.Administration.Commands.ApproveDataset;
using ParkingTracker.Backend.Application.Features.Administration.Commands.DiscardDataset;
using ParkingTracker.Backend.Application.Features.Administration.Queries.ListDatasets;
using ParkingTracker.Contracts.Features.Admin;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.DatasetSnapshots.ValueObjects;
using Pivot.Framework.Application.Abstractions.Messaging;

namespace ParkingTracker.ApiService.Features.Admin;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The admin endpoints of the dataset snapshots (architecture 5.5, 5.6): the list with row counts, status and the reason a
///              guard refused one, the approval of a rejected snapshot, which its area publishes, and its discard, which deletes it
///              with its rows. Only a rejected snapshot can be approved or discarded; any other status is 409.
/// </summary>
[Tags("Admin")]
public sealed class AdminDatasetsController : AdminController
{
	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="AdminDatasetsController"/> class.
	/// </summary>
	/// <param name="sender">Sends the queries and commands to their handlers.</param>
	public AdminDatasetsController(ISender sender)
		: base(sender)
	{
	}
	#endregion

	#region Endpoints
	/// <summary>
	/// Lists the dataset snapshots.
	/// </summary>
	/// <param name="area">The code of the area to narrow to.</param>
	/// <param name="source">The source to narrow to.</param>
	/// <param name="status">The status to narrow to.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>200 with the snapshots, 400 for a filter that is not valid, 401, 403, 429.</returns>
	[HttpGet("datasets")]
	[EndpointName("listDatasets")]
	[EndpointSummary("List the dataset snapshots")]
	[EndpointDescription("Returns at most 200 dataset snapshots, newest first, narrowed by the optional query values area (an area code), source (Zones, Spaces, Mailles, AddressPoints, Rules, Works, CarParks, Chargers, CityDocuments or AreaOutlines) and status (Staged, Validated, Published, Rejected or Superseded), with the row count and, for a refused snapshot, the reason. Admins only. Limited per account: 60 requests per minute with a burst of 20.")]
	[ProducesResponseType<DatasetSnapshotsResponse>(StatusCodes.Status200OK, "application/json")]
	[ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
	public async Task<IActionResult> List(
		[FromQuery(Name = "area")] string? area,
		[FromQuery(Name = "source")] SourceKind? source,
		[FromQuery(Name = "status")] SnapshotStatus? status,
		CancellationToken cancellationToken)
	{
		var result = await Sender.Send(new ListDatasetsQuery(area, source, status), cancellationToken).ConfigureAwait(false);
		return result.IsFailure ? HandleFailure(result) : Ok(new DatasetSnapshotsResponse(result.Value.Select(AdminMapper.ToResponse).ToList()));
	}

	/// <summary>
	/// Approves a rejected snapshot, which its area then publishes.
	/// </summary>
	/// <param name="id">The identifier of the snapshot.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>204 when the snapshot is published; 401, 403, 404 for an unknown snapshot, 409 for a snapshot that is not rejected or a save that lost a race, 429.</returns>
	[HttpPost("datasets/{id:guid}/approval")]
	[EndpointName("approveDataset")]
	[EndpointSummary("Approve a rejected snapshot")]
	[EndpointDescription("Publishes a snapshot the publication guard refused, without asking the guard again: the area serves its rows from now on, the snapshot it replaces is superseded and the publication events are written in the same save. 409 for a snapshot that is not rejected, 404 for an unknown one. Admins only. Limited per account: 60 requests per minute with a burst of 20.")]
	[ProducesResponseType(StatusCodes.Status204NoContent)]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
	public async Task<IActionResult> Approve(Guid id, CancellationToken cancellationToken)
	{
		var result = await Sender.Send(new ApproveDatasetCommand(id), cancellationToken).ConfigureAwait(false);
		return result.IsFailure ? HandleFailure(result) : NoContent();
	}

	/// <summary>
	/// Discards a rejected snapshot.
	/// </summary>
	/// <param name="id">The identifier of the snapshot.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>204 when the snapshot and its rows are deleted; 401, 403, 404 for an unknown snapshot, 409 for a snapshot that is not rejected or a save that lost a race, 429.</returns>
	[HttpDelete("datasets/{id:guid}")]
	[EndpointName("discardDataset")]
	[EndpointSummary("Discard a rejected snapshot")]
	[EndpointDescription("Deletes a snapshot the publication guard refused, with its rows. Only a rejected snapshot can be discarded: 409 for any other status, so the dataset an area serves can never be deleted here. 404 for an unknown snapshot. Admins only. Limited per account: 60 requests per minute with a burst of 20.")]
	[ProducesResponseType(StatusCodes.Status204NoContent)]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
	public async Task<IActionResult> Discard(Guid id, CancellationToken cancellationToken)
	{
		var result = await Sender.Send(new DiscardDatasetCommand(id), cancellationToken).ConfigureAwait(false);
		return result.IsFailure ? HandleFailure(result) : NoContent();
	}
	#endregion
}
