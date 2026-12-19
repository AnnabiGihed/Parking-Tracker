using Asp.Versioning;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using ParkingTracker.ApiService.Features.ParkingData;
using ParkingTracker.ApiService.Features.RateLimiting;
using ParkingTracker.Backend.Application.Features.Availability.Commands.RecordEvent;
using ParkingTracker.Backend.Application.Features.Availability.Errors;
using ParkingTracker.Backend.Application.Features.Availability.Queries.GetAvailability;
using ParkingTracker.Contracts.Features.Availability;
using Pivot.Framework.Application.Abstractions.Messaging;
using Pivot.Framework.Authentication.Models;
using Pivot.Framework.Containers.API.Abstractions;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.ApiService.Features.Availability;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The two routes of spot availability (ADR-0045 section 7). The event route takes what a driver who consented shares and answers
///              202 without a body, counted or not, so a caller cannot tell a repeat from a count; it never logs the body or the segment.
///              The read route answers the state of a box from memory with a strong tag and a one-minute private cache, never with a count,
///              and answers "no signal" as an empty success. Both need a valid access token (the fallback policy of the host); the account
///              comes from the <c>sub</c> claim, never from the request.
/// </summary>
[Route("api/v{version:apiVersion}/availability")]
[ApiVersion(1.0)]
[EnableRateLimiting(RateLimitSettings.DataPolicyName)]
[Tags("Availability")]
public sealed class AvailabilityController : ApiController
{
	#region Constants
	/// <summary>
	/// The request header that names the version of the app that sent an event, as <c>major.minor.build</c>. It is compared with the minimum and never stored.
	/// </summary>
	public const string AppVersionHeader = "X-App-Version"; // not-user-text: an HTTP header name

	/// <summary>
	/// The cache header of the read: the phone may reuse it for a minute.
	/// </summary>
	private const string ReadCacheControl = "private, max-age=60";
	#endregion

	#region Fields
	/// <summary>
	/// The signed-in user of the request.
	/// </summary>
	private readonly ICurrentUser currentUser;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="AvailabilityController"/> class.
	/// </summary>
	/// <param name="sender">Sends the commands and queries to their handlers.</param>
	/// <param name="currentUser">The signed-in user of the request.</param>
	public AvailabilityController(ISender sender, ICurrentUser currentUser)
		: base(sender)
	{
		this.currentUser = currentUser;
	}
	#endregion

	#region Endpoints
	/// <summary>
	/// Takes in one event of spot availability.
	/// </summary>
	/// <param name="request">The kind and the segment.</param>
	/// <param name="appVersion">The version of the app that sent the event, from the <c>X-App-Version</c> header; compared with the minimum and never stored.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>202 without a body, also when the event is not counted; 400 for an unknown kind or segment; 401 without a valid access token; 403 without consent; 429 beyond the limit; 503 while the feature is off.</returns>
	[HttpPost("events")]
	[EnableRateLimiting(RateLimitSettings.AvailabilityPolicyName)]
	[EndpointName("postAvailabilityEvent")]
	[EndpointSummary("Share when a car parked or left a street segment")]
	[EndpointDescription("Takes in one event of the signed-in driver, who consented in the preferences (shareAvailability): kind is Parked or Left and segment is the key of a street segment as GET /zones gives it. The answer is 202 without a body whether or not the event is counted (a repeat in 30 minutes, an account younger than 7 days or an app older than the minimum, named by the X-App-Version header, is answered and not counted). 400 for an unknown kind or segment (a segment retired in the last 30 days still resolves), 403 without consent, 503 while the feature is switched off. The server keeps no account next to the segment and takes the time from the moment it receives the event. Limited per account: 20 events per hour.")]
	[ProducesResponseType(StatusCodes.Status202Accepted)]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable, "application/problem+json")]
	public async Task<IActionResult> PostEvent([FromBody] AvailabilityEventRequest request, [FromHeader(Name = AppVersionHeader)] string? appVersion, CancellationToken cancellationToken)
	{
		if (currentUser.UserId is not { } accountId)
		{
			return Unauthorized();
		}

		var result = await Sender.Send(new RecordAvailabilityEventCommand(accountId, request.Kind, request.Segment, appVersion), cancellationToken).ConfigureAwait(false);
		return result.IsSuccess ? Accepted() : FailureOf(result);
	}

	/// <summary>
	/// Reads which street segments of a box are available.
	/// </summary>
	/// <param name="boundingBox">The box as minLon,minLat,maxLon,maxLat in EPSG:4326.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>200 with the state, 304 for a matching If-None-Match, 400 for a bad box, 401, 429.</returns>
	[HttpGet]
	[EndpointName("getAvailability")]
	[EndpointSummary("Get which street segments of a box are available")]
	[EndpointDescription("Returns asOf (the bucket boundary the state was computed at, in UTC), enabledAreas (the areas of the box where availability is published) and available (the keys of the available segments of those areas). A segment of an enabled area that is not listed is not available; an area that is not enabled gives no signal, which never means full. While the feature is off or too few drivers take part, enabledAreas and available are empty and the answer is still 200. The answer holds no count. It changes at most every 10 minutes, carries a strong ETag and Cache-Control: private, max-age=60, and a matching If-None-Match gives 304. Same box limits as the zones. Limited per account: 120 requests per minute with a burst of 30.")]
	[ProducesResponseType<AvailabilityResponse>(StatusCodes.Status200OK, "application/json")]
	[ProducesResponseType(StatusCodes.Status304NotModified)]
	[ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
	public async Task<IActionResult> Get([FromQuery(Name = "bbox")] string? boundingBox, CancellationToken cancellationToken)
	{
		var result = await Sender.Send(new GetAvailabilityQuery(boundingBox), cancellationToken).ConfigureAwait(false);
		if (result.IsFailure)
		{
			return HandleFailure(result);
		}

		var answer = result.Value;
		Response.Headers.ETag = answer.EntityTag;
		Response.Headers.CacheControl = ReadCacheControl;
		return ParkingDataController.MatchesAny(Request.Headers.IfNoneMatch.ToString(), answer.EntityTag)
			? StatusCode(StatusCodes.Status304NotModified)
			: Ok(new AvailabilityResponse(answer.AsOf, answer.EnabledAreas, answer.Available));
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Maps a refused event: 503 for a feature that is off, 403 for a missing consent, the usual mapping for the rest.
	/// </summary>
	/// <param name="result">The failed result.</param>
	/// <returns>The problem answer.</returns>
	private IActionResult FailureOf(Result result)
	{
		var status = result.Error.Code switch
		{
			AvailabilityErrors.DisabledCode => StatusCodes.Status503ServiceUnavailable,
			AvailabilityErrors.ConsentMissingCode => StatusCodes.Status403Forbidden,
			_ => 0,
		};
		if (status == 0)
		{
			return HandleFailure(result);
		}

		Response.Headers.CacheControl = "no-store";
		return StatusCode(status, new ProblemDetails { Status = status, Title = "Spot availability refused", Type = result.Error.Code, Detail = result.Error.Message }); // not-user-text: placeholder title that the problem texts filter replaces from the resources
	}
	#endregion
}
