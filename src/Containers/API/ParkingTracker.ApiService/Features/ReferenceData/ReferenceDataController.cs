using Microsoft.AspNetCore.Mvc;
using ParkingTracker.ApiService.Features.ParkingData;
using ParkingTracker.Backend.Application.Features.PublishedData.Queries.GetReferenceData;
using ParkingTracker.Contracts.Features.ReferenceData;
using Pivot.Framework.Application.Abstractions.Messaging;

namespace ParkingTracker.ApiService.Features.ReferenceData;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Serves the reference data of the phone (ADR-0043): the municipalities, the City sectors and the tolerance sectors in one
///              answer, with the moment each was published. It shares the route, the sign-in and the <c>data</c> rate limit of the
///              other data endpoints, but its answer is revalidated on every use (<c>private, no-cache</c>) instead of cached for
///              minutes, because the phone keeps it in memory and asks again with the entity tag: a data change must reach it at
///              once, and a <c>304</c> costs almost nothing.
/// </summary>
[Tags("Reference data")]
public sealed class ReferenceDataController : ParkingDataController
{
	#region Properties
	/// <inheritdoc />
	protected override string CacheControl => "private, no-cache";
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="ReferenceDataController"/> class.
	/// </summary>
	/// <param name="sender">Sends the queries to their handlers.</param>
	public ReferenceDataController(ISender sender)
		: base(sender)
	{
	}
	#endregion

	#region Endpoints
	/// <summary>
	/// Reads the reference data.
	/// </summary>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>200 with the three lists and when each was published, 304 for a matching If-None-Match, 401, 429, or 503 when a list was never published.</returns>
	[HttpGet("reference-data")]
	[EndpointName("getReferenceData")]
	[EndpointSummary("Get the reference data")]
	[EndpointDescription("Returns the municipalities, the residents' sectors of the City of Brussels and the sectors that carry tolerance agreements in one answer, with the moment each list was published (asOf). Reference data does not go stale: no age makes it 503, and the answer says how old it is. It is 503 with the problem type parking-data-stale only when a list was never published. The strong ETag is the hash of the published snapshots and changes only when a list is published again; the answer is private, no-cache, so send If-None-Match to revalidate (304 with no body). Limited per account: 120 requests per minute with a burst of 30.")]
	[ProducesResponseType<ReferenceDataResponse>(StatusCodes.Status200OK, "application/json")]
	[ProducesResponseType(StatusCodes.Status304NotModified)]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable, "application/problem+json")]
	public async Task<IActionResult> GetReferenceData(CancellationToken cancellationToken)
	{
		var result = await Sender.Send(new GetReferenceDataQuery(), cancellationToken).ConfigureAwait(false);
		return Answer(result, answer => ReferenceDataMapper.ToResponse(answer.Rows[0], answer.Freshness));
	}
	#endregion
}
