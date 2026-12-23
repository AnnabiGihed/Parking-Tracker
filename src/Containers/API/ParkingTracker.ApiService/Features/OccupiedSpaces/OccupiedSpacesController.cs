using Asp.Versioning;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using ParkingTracker.ApiService.Features.RateLimiting;
using ParkingTracker.Backend.Application.Features.OccupiedSpaces.Queries.GetOccupiedSpaces;
using ParkingTracker.Contracts.Features.OccupiedSpaces;
using Pivot.Framework.Application.Abstractions.Messaging;
using Pivot.Framework.Containers.API.Abstractions;

namespace ParkingTracker.ApiService.Features.OccupiedSpaces;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The occupied parking spaces of a box (ADR-0054), for every signed-in user. A space is taken and freed with the parked car
///              (<c>/me/parking-session</c>), so there is only a read here. The answer holds positions and nothing else, and no log line names one.
/// </summary>
[Route("api/v{version:apiVersion}/occupied-spaces")]
[ApiVersion(1.0)]
[EnableRateLimiting(RateLimitSettings.DataPolicyName)]
[Tags("Occupied spaces")]
public sealed class OccupiedSpacesController : ApiController
{
	#region Constants
	/// <summary>
	/// The cache header of the read. It is shorter than the minute after which the phone asks again, so each refresh is a fresh answer.
	/// </summary>
	private const string ReadCacheControl = "private, max-age=30";
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="OccupiedSpacesController"/> class.
	/// </summary>
	/// <param name="sender">Sends the query to its handler.</param>
	public OccupiedSpacesController(ISender sender)
		: base(sender)
	{
	}
	#endregion

	#region Endpoints
	/// <summary>
	/// Reads the occupied parking spaces of a box.
	/// </summary>
	/// <param name="boundingBox">The box as minLon,minLat,maxLon,maxLat in EPSG:4326.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>200 with the positions, 400 for a bad box or one with too many spaces, 401, 429.</returns>
	[HttpGet]
	[EndpointName("getOccupiedSpaces")]
	[EndpointSummary("Get the occupied parking spaces of a box")]
	[EndpointDescription("Returns the positions of the marked parking spaces that a driver who shares (shareOccupiedSpace) confirmed and has not left yet. A position holds no account, count or time. A space that is not listed is not known to be free: only the cars of drivers who share are known. A space without news disappears after 72 hours. While occupied spaces are switched off the list is empty and the answer is still 200. Sent with Cache-Control: private, max-age=30. Same box limits as the reserved spaces. Limited per account: 120 requests per minute with a burst of 30.")]
	[ProducesResponseType<OccupiedSpacesResponse>(StatusCodes.Status200OK, "application/json")]
	[ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
	public async Task<IActionResult> Get([FromQuery(Name = "bbox")] string? boundingBox, CancellationToken cancellationToken)
	{
		var result = await Sender.Send(new GetOccupiedSpacesQuery(boundingBox), cancellationToken).ConfigureAwait(false);
		if (result.IsFailure)
		{
			return HandleFailure(result);
		}

		Response.Headers.CacheControl = ReadCacheControl;
		return Ok(new OccupiedSpacesResponse([.. result.Value.Select(position => new OccupiedSpaceResponse(position.Latitude, position.Longitude))]));
	}
	#endregion
}
