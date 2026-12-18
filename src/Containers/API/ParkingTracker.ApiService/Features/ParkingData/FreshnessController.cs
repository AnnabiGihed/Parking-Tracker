using Microsoft.AspNetCore.Mvc;
using ParkingTracker.Backend.Application.Features.PublishedData.Queries.GetFreshness;
using ParkingTracker.Backend.Application.Features.PublishedData.Queries.GetOfficialDocuments;
using ParkingTracker.Contracts.Features.ParkingData.Freshness;
using ParkingTracker.Contracts.Features.ParkingData.OfficialDocuments;
using Pivot.Framework.Application.Abstractions.Messaging;

namespace ParkingTracker.ApiService.Features.ParkingData;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The freshness report of every area and the fingerprints of the official City documents (architecture 5.5). The report
///              answers whatever the status, because it is what the status is; it is never cached. The documents are a data answer
///              like the others, so they are refused with 503 when the last check is older than seven hours.
/// </summary>
[Tags("Parking data")]
public sealed class FreshnessController : ParkingDataController
{
	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="FreshnessController"/> class.
	/// </summary>
	/// <param name="sender">Sends the queries to their handlers.</param>
	public FreshnessController(ISender sender)
		: base(sender)
	{
	}
	#endregion

	#region Endpoints
	/// <summary>
	/// Reads the freshness of every source of every area.
	/// </summary>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>200 with one entry per area and source, 401 without a valid access token, 429 beyond the limit.</returns>
	[HttpGet("freshness")]
	[EndpointName("getFreshness")]
	[EndpointSummary("Get the freshness of every area")]
	[EndpointDescription("Returns, for every coverage area, the sources its refresh jobs publish with the moment each was last verified and its status: Fresh, Stale, Failing or Missing. It answers whatever the statuses are, and is not cached. Limited per account: 120 requests per minute with a burst of 30.")]
	[ProducesResponseType<FreshnessReportResponse>(StatusCodes.Status200OK, "application/json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
	public async Task<IActionResult> GetFreshness(CancellationToken cancellationToken)
	{
		var result = await Sender.Send(new GetFreshnessQuery(), cancellationToken).ConfigureAwait(false);
		if (result.IsFailure)
		{
			return HandleFailure(result);
		}

		Response.Headers.CacheControl = "private, no-cache";
		return Ok(new FreshnessReportResponse(ParkingDataMapper.ToResponse(result.Value)));
	}

	/// <summary>
	/// Reads the fingerprints of the official City documents.
	/// </summary>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>200 with the fingerprints, 304 for a matching If-None-Match, 401, 429, or 503 when the last check is older than seven hours.</returns>
	[HttpGet("official-lists/status")]
	[EndpointName("getOfficialListsStatus")]
	[EndpointSummary("Get the official City documents as last checked")]
	[EndpointDescription("Returns the fingerprint (address, entity tag, size, last-modified date and SHA-256) of each official City sector document as the server last checked it, with checkedAt and the freshness. The app compares the fingerprints with those its street lists were built from to decide Ok or Changed; a check older than seven hours is 503 with the problem type parking-data-stale, which the app reads as Unverified. Limited per account: 120 requests per minute with a burst of 30.")]
	[ProducesResponseType<OfficialListsStatusResponse>(StatusCodes.Status200OK, "application/json")]
	[ProducesResponseType(StatusCodes.Status304NotModified)]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable, "application/problem+json")]
	public async Task<IActionResult> GetOfficialListsStatus(CancellationToken cancellationToken)
	{
		var result = await Sender.Send(new GetOfficialDocumentsQuery(), cancellationToken).ConfigureAwait(false);
		return Answer(result, answer => new OfficialListsStatusResponse(answer.Rows.Select(ParkingDataMapper.ToResponse).ToList(), ParkingDataMapper.OldestVerification(answer.Freshness), ParkingDataMapper.ToResponse(answer.Freshness)));
	}
	#endregion
}
