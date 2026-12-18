using Microsoft.AspNetCore.Mvc;
using ParkingTracker.Backend.Application.Features.PublishedData.Queries.GetParkingRules;
using ParkingTracker.Backend.Application.Features.PublishedData.Queries.GetWorks;
using ParkingTracker.Contracts.Features.ParkingData.ParkingRules;
using ParkingTracker.Contracts.Features.ParkingData.Works;
using Pivot.Framework.Application.Abstractions.Messaging;

namespace ParkingTracker.ApiService.Features.ParkingData;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The region data that depends on the time (architecture 5.5): the parking rules in force and the roadworks and events
///              active at a moment, which default to now in Brussels time. The filtering is the one the phone applies to the same
///              upstream texts (ADR-0034).
/// </summary>
[Tags("Parking data")]
public sealed class RuleDataController : ParkingDataController
{
	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="RuleDataController"/> class.
	/// </summary>
	/// <param name="sender">Sends the queries to their handlers.</param>
	public RuleDataController(ISender sender)
		: base(sender)
	{
	}
	#endregion

	#region Endpoints
	/// <summary>
	/// Reads the parking rules in force at a moment.
	/// </summary>
	/// <param name="code">The zone code; every rule when omitted.</param>
	/// <param name="at">The moment as ISO 8601 text, with an offset; now when omitted.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>200 with the rules and their freshness, 304 for a matching If-None-Match, 400, 401, 429, or 503 when the data is not fresh.</returns>
	[HttpGet("parking-rules")]
	[EndpointName("getParkingRules")]
	[EndpointSummary("Get the parking rules in force")]
	[EndpointDescription("Returns the parking rules in force at the moment at (ISO 8601 with an offset, for example 2026-12-02T09:30:00+01:00; a value without an offset is read as UTC; now when omitted), for the zone code or for every code when it is omitted. When several rules of a code are in force, the one that started last wins. The answer carries the freshness of the rules dataset; stale, failing or missing data is 503 with the problem type parking-data-stale. The ETag changes with the snapshot and with the exact at, or with the minute when at is omitted. Limited per account: 120 requests per minute with a burst of 30.")]
	[ProducesResponseType<ParkingRulesResponse>(StatusCodes.Status200OK, "application/json")]
	[ProducesResponseType(StatusCodes.Status304NotModified)]
	[ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable, "application/problem+json")]
	public async Task<IActionResult> GetParkingRules([FromQuery] string? code, [FromQuery] string? at, CancellationToken cancellationToken)
	{
		var result = await Sender.Send(new GetParkingRulesQuery(code, at), cancellationToken).ConfigureAwait(false);
		return Answer(result, answer => new ParkingRulesResponse(answer.Rows.Select(ParkingDataMapper.ToResponse).ToList(), answer.At!.Value, ParkingDataMapper.ToResponse(answer.Freshness)));
	}

	/// <summary>
	/// Reads the roadworks and events active at a moment inside a bounding box.
	/// </summary>
	/// <param name="boundingBox">The box as minLon,minLat,maxLon,maxLat in EPSG:4326.</param>
	/// <param name="at">The moment as ISO 8601 text, with an offset; now when omitted.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>200 with the items and their freshness, 304 for a matching If-None-Match, 400, 401, 429, or 503 when the data is not fresh.</returns>
	[HttpGet("works")]
	[EndpointName("getWorks")]
	[EndpointSummary("Get the roadworks active at a moment")]
	[EndpointDescription("Returns the roadworks and events that intersect the bounding box bbox and are active at the moment at (ISO 8601 with an offset; a value without an offset is read as UTC; now when omitted). Roadworks are compared by the Brussels date of the moment, events by their start and end instants. Same box limits, caching and 503 rule as the zones; roadworks are fresh for three hours. A box with more rows than the cap of its source (3000 street surfaces, 5000 of every other layer) is 413 with the problem type box-too-large (send a smaller box). Limited per account: 120 requests per minute with a burst of 30.")]
	[ProducesResponseType<WorksResponse>(StatusCodes.Status200OK, "application/json")]
	[ProducesResponseType(StatusCodes.Status304NotModified)]
	[ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status413PayloadTooLarge, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable, "application/problem+json")]
	public async Task<IActionResult> GetWorks([FromQuery(Name = "bbox")] string? boundingBox, [FromQuery] string? at, CancellationToken cancellationToken)
	{
		var result = await Sender.Send(new GetWorksQuery(boundingBox, at), cancellationToken).ConfigureAwait(false);
		return Answer(result, answer => new WorksResponse(answer.Rows.Select(ParkingDataMapper.ToResponse).ToList(), answer.At!.Value, ParkingDataMapper.ToResponse(answer.Freshness)));
	}
	#endregion
}
