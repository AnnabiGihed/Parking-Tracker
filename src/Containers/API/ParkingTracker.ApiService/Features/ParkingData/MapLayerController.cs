using Microsoft.AspNetCore.Mvc;
using ParkingTracker.Backend.Application.Features.PublishedData.Queries.GetCarParks;
using ParkingTracker.Backend.Application.Features.PublishedData.Queries.GetChargingPoints;
using ParkingTracker.Contracts.Features.ParkingData.CarParks;
using ParkingTracker.Contracts.Features.ParkingData.ChargingPoints;
using Pivot.Framework.Application.Abstractions.Messaging;

namespace ParkingTracker.ApiService.Features.ParkingData;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The map-only layers of the region (architecture 5.5): car parks and charging points. They are shown with their age and
///              never used for a verdict; their maximum age is seven days.
/// </summary>
[Tags("Parking data")]
public sealed class MapLayerController : ParkingDataController
{
	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="MapLayerController"/> class.
	/// </summary>
	/// <param name="sender">Sends the queries to their handlers.</param>
	public MapLayerController(ISender sender)
		: base(sender)
	{
	}
	#endregion

	#region Endpoints
	/// <summary>
	/// Reads the car parks inside a bounding box.
	/// </summary>
	/// <param name="boundingBox">The box as minLon,minLat,maxLon,maxLat in EPSG:4326.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>200 with the car parks, 304 for a matching If-None-Match, 400, 401, 429, or 503 when the data is older than seven days.</returns>
	[HttpGet("car-parks")]
	[EndpointName("getCarParks")]
	[EndpointSummary("Get the car parks of a box")]
	[EndpointDescription("Returns the published car parks inside the bounding box bbox as map markers, with asOf (when the data was last verified) and the freshness of the dataset. Fresh for seven days; older data is 503 with the problem type parking-data-stale. Same box limits and caching as the zones. A box with more rows than the cap of its source (3000 street surfaces, 5000 of every other layer) is 413 with the problem type box-too-large (send a smaller box). Limited per account: 120 requests per minute with a burst of 30.")]
	[ProducesResponseType<CarParksResponse>(StatusCodes.Status200OK, "application/json")]
	[ProducesResponseType(StatusCodes.Status304NotModified)]
	[ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status413PayloadTooLarge, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable, "application/problem+json")]
	public async Task<IActionResult> GetCarParks([FromQuery(Name = "bbox")] string? boundingBox, CancellationToken cancellationToken)
	{
		var result = await Sender.Send(new GetCarParksQuery(boundingBox), cancellationToken).ConfigureAwait(false);
		return Answer(result, answer => new CarParksResponse(answer.Rows.Select(ParkingDataMapper.ToResponse).ToList(), ParkingDataMapper.OldestVerification(answer.Freshness), ParkingDataMapper.ToResponse(answer.Freshness)));
	}

	/// <summary>
	/// Reads the charging points inside a bounding box.
	/// </summary>
	/// <param name="boundingBox">The box as minLon,minLat,maxLon,maxLat in EPSG:4326.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>200 with the charging points, 304 for a matching If-None-Match, 400, 401, 429, or 503 when the data is older than seven days.</returns>
	[HttpGet("charging-points")]
	[EndpointName("getChargingPoints")]
	[EndpointSummary("Get the charging points of a box")]
	[EndpointDescription("Returns the published charging points inside the bounding box bbox as map markers, with asOf (when the data was last verified) and the freshness of the dataset. Fresh for seven days; older data is 503 with the problem type parking-data-stale. Same box limits and caching as the zones. A box with more rows than the cap of its source (3000 street surfaces, 5000 of every other layer) is 413 with the problem type box-too-large (send a smaller box). Limited per account: 120 requests per minute with a burst of 30.")]
	[ProducesResponseType<ChargingPointsResponse>(StatusCodes.Status200OK, "application/json")]
	[ProducesResponseType(StatusCodes.Status304NotModified)]
	[ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status413PayloadTooLarge, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable, "application/problem+json")]
	public async Task<IActionResult> GetChargingPoints([FromQuery(Name = "bbox")] string? boundingBox, CancellationToken cancellationToken)
	{
		var result = await Sender.Send(new GetChargingPointsQuery(boundingBox), cancellationToken).ConfigureAwait(false);
		return Answer(result, answer => new ChargingPointsResponse(answer.Rows.Select(ParkingDataMapper.ToResponse).ToList(), ParkingDataMapper.OldestVerification(answer.Freshness), ParkingDataMapper.ToResponse(answer.Freshness)));
	}
	#endregion
}
