using Microsoft.AspNetCore.Mvc;
using ParkingTracker.Backend.Application.Features.PublishedData.Queries.GetAddressPoints;
using ParkingTracker.Backend.Application.Features.PublishedData.Queries.GetMailleOptions;
using ParkingTracker.Backend.Application.Features.PublishedData.Queries.GetMailles;
using ParkingTracker.Backend.Application.Features.PublishedData.Queries.GetReservedSpaces;
using ParkingTracker.Backend.Application.Features.PublishedData.Queries.GetZones;
using ParkingTracker.Contracts.Features.ParkingData.AddressPoints;
using ParkingTracker.Contracts.Features.ParkingData.Mailles;
using ParkingTracker.Contracts.Features.ParkingData.ReservedSpaces;
using ParkingTracker.Contracts.Features.ParkingData.Zones;
using Pivot.Framework.Application.Abstractions.Messaging;

namespace ParkingTracker.ApiService.Features.ParkingData;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The street data of the municipalities (architecture 5.5): surfaces, reserved spaces, mailles with their card-form options
///              and address points, each read from the published snapshots inside a bounding box. Every answer carries its freshness
///              and is refused with 503 when a dataset it draws from is not fresh.
/// </summary>
[Tags("Parking data")]
public sealed class StreetDataController : ParkingDataController
{
	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="StreetDataController"/> class.
	/// </summary>
	/// <param name="sender">Sends the queries to their handlers.</param>
	public StreetDataController(ISender sender)
		: base(sender)
	{
	}
	#endregion

	#region Endpoints
	/// <summary>
	/// Reads the street surfaces inside a bounding box.
	/// </summary>
	/// <param name="boundingBox">The box as minLon,minLat,maxLon,maxLat in EPSG:4326.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>200 with the surfaces and their freshness, 304 for a matching If-None-Match, 400, 401, 429, or 503 when the data is not fresh.</returns>
	[HttpGet("zones")]
	[EndpointName("getZones")]
	[EndpointSummary("Get the street surfaces of a box")]
	[EndpointDescription("Returns the published street surfaces that intersect the bounding box bbox, with their zone and the freshness of every dataset used. Geometries are in EPSG:3857 as upstream sent them. The box is minLon,minLat,maxLon,maxLat in EPSG:4326, inside the Brussels region and at most 0.08 degrees of longitude by 0.05 degrees of latitude (400 otherwise). When a dataset is stale, failing or missing, the answer is 503 with the problem type parking-data-stale. The ETag is a hash of the snapshots served; a matching If-None-Match answers 304. A box with more rows than the cap of its source (3000 street surfaces, 5000 of every other layer) is 413 with the problem type box-too-large (send a smaller box). Limited per account: 120 requests per minute with a burst of 30.")]
	[ProducesResponseType<ZonesResponse>(StatusCodes.Status200OK, "application/json")]
	[ProducesResponseType(StatusCodes.Status304NotModified)]
	[ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status413PayloadTooLarge, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable, "application/problem+json")]
	public async Task<IActionResult> GetZones([FromQuery(Name = "bbox")] string? boundingBox, CancellationToken cancellationToken)
	{
		var result = await Sender.Send(new GetZonesQuery(boundingBox), cancellationToken).ConfigureAwait(false);
		return Answer(result, answer => new ZonesResponse(answer.Rows.Select(ParkingDataMapper.ToResponse).ToList(), ParkingDataMapper.ToResponse(answer.Freshness)));
	}

	/// <summary>
	/// Reads the reserved on-street spaces inside a bounding box.
	/// </summary>
	/// <param name="boundingBox">The box as minLon,minLat,maxLon,maxLat in EPSG:4326.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>200 with the spaces and their freshness, 304 for a matching If-None-Match, 400, 401, 429, or 503 when the data is not fresh.</returns>
	[HttpGet("reserved-spaces")]
	[EndpointName("getReservedSpaces")]
	[EndpointSummary("Get the reserved spaces of a box")]
	[EndpointDescription("Returns the published on-street spaces inside the bounding box bbox with their reservation type and the freshness of the dataset. Same box limits, caching and 503 rule as the zones. A box with more rows than the cap of its source (3000 street surfaces, 5000 of every other layer) is 413 with the problem type box-too-large (send a smaller box). Limited per account: 120 requests per minute with a burst of 30.")]
	[ProducesResponseType<ReservedSpacesResponse>(StatusCodes.Status200OK, "application/json")]
	[ProducesResponseType(StatusCodes.Status304NotModified)]
	[ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status413PayloadTooLarge, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable, "application/problem+json")]
	public async Task<IActionResult> GetReservedSpaces([FromQuery(Name = "bbox")] string? boundingBox, CancellationToken cancellationToken)
	{
		var result = await Sender.Send(new GetReservedSpacesQuery(boundingBox), cancellationToken).ConfigureAwait(false);
		return Answer(result, answer => new ReservedSpacesResponse(answer.Rows.Select(ParkingDataMapper.ToResponse).ToList(), ParkingDataMapper.ToResponse(answer.Freshness)));
	}

	/// <summary>
	/// Reads the mailles inside a bounding box.
	/// </summary>
	/// <param name="boundingBox">The box as minLon,minLat,maxLon,maxLat in EPSG:4326.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>200 with the mailles and their freshness, 304 for a matching If-None-Match, 400, 401, 429, or 503 when the data is not fresh.</returns>
	[HttpGet("mailles")]
	[EndpointName("getMailles")]
	[EndpointSummary("Get the mailles of a box")]
	[EndpointDescription("Returns the published mailles that intersect the bounding box bbox, geometries in EPSG:3857, with the freshness of every dataset used. Same box limits, caching and 503 rule as the zones. A box with more rows than the cap of its source (3000 street surfaces, 5000 of every other layer) is 413 with the problem type box-too-large (send a smaller box). Limited per account: 120 requests per minute with a burst of 30.")]
	[ProducesResponseType<MaillesResponse>(StatusCodes.Status200OK, "application/json")]
	[ProducesResponseType(StatusCodes.Status304NotModified)]
	[ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status413PayloadTooLarge, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable, "application/problem+json")]
	public async Task<IActionResult> GetMailles([FromQuery(Name = "bbox")] string? boundingBox, CancellationToken cancellationToken)
	{
		var result = await Sender.Send(new GetMaillesQuery(boundingBox), cancellationToken).ConfigureAwait(false);
		return Answer(result, answer => new MaillesResponse(answer.Rows.Select(ParkingDataMapper.ToResponse).ToList(), ParkingDataMapper.ToResponse(answer.Freshness)));
	}

	/// <summary>
	/// Reads the maille options of a municipality for the card form.
	/// </summary>
	/// <param name="municipality">The code of the municipality.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>200 with the options and their freshness, 304 for a matching If-None-Match, 400, 401, 429, or 503 when the data is not fresh or no mailles are published.</returns>
	[HttpGet("mailles/options")]
	[EndpointName("getMailleOptions")]
	[EndpointSummary("Get the maille options of a municipality")]
	[EndpointDescription("Returns one option per zone code of the published mailles of the region, for the card form; the municipality must be a valid area code and the caller keeps the codes of its own municipality, because maille codes cross municipal borders. No published mailles answers 503 like data that is not fresh. Same caching and 503 rule as the zones. Limited per account: 120 requests per minute with a burst of 30.")]
	[ProducesResponseType<MailleOptionsResponse>(StatusCodes.Status200OK, "application/json")]
	[ProducesResponseType(StatusCodes.Status304NotModified)]
	[ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable, "application/problem+json")]
	public async Task<IActionResult> GetMailleOptions([FromQuery] string? municipality, CancellationToken cancellationToken)
	{
		var result = await Sender.Send(new GetMailleOptionsQuery(municipality), cancellationToken).ConfigureAwait(false);
		return Answer(result, answer => new MailleOptionsResponse(answer.Rows.Select(ParkingDataMapper.ToResponse).ToList(), ParkingDataMapper.ToResponse(answer.Freshness)));
	}

	/// <summary>
	/// Reads the address points inside a bounding box.
	/// </summary>
	/// <param name="boundingBox">The box as minLon,minLat,maxLon,maxLat in EPSG:4326.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>200 with the points and their freshness, 304 for a matching If-None-Match, 400, 401, 429, or 503 when the data is not fresh.</returns>
	[HttpGet("address-points")]
	[EndpointName("getAddressPoints")]
	[EndpointSummary("Get the address points of a box")]
	[EndpointDescription("Returns the published address points inside the bounding box bbox, positions in EPSG:3857, with the freshness of every dataset used. Same box limits, caching and 503 rule as the zones. A box with more rows than the cap of its source (3000 street surfaces, 5000 of every other layer) is 413 with the problem type box-too-large (send a smaller box). Limited per account: 120 requests per minute with a burst of 30.")]
	[ProducesResponseType<AddressPointsResponse>(StatusCodes.Status200OK, "application/json")]
	[ProducesResponseType(StatusCodes.Status304NotModified)]
	[ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status413PayloadTooLarge, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable, "application/problem+json")]
	public async Task<IActionResult> GetAddressPoints([FromQuery(Name = "bbox")] string? boundingBox, CancellationToken cancellationToken)
	{
		var result = await Sender.Send(new GetAddressPointsQuery(boundingBox), cancellationToken).ConfigureAwait(false);
		return Answer(result, answer => new AddressPointsResponse(answer.Rows.Select(ParkingDataMapper.ToResponse).ToList(), ParkingDataMapper.ToResponse(answer.Freshness)));
	}
	#endregion
}
