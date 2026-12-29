using Asp.Versioning;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using ParkingTracker.ApiService.Features.RateLimiting;
using ParkingTracker.Backend.Application.Features.AccountResources.Commands.ChangeParkingTimer;
using ParkingTracker.Backend.Application.Features.AccountResources.Commands.DeleteParkingSession;
using ParkingTracker.Backend.Application.Features.AccountResources.Commands.SaveParkingSession;
using ParkingTracker.Backend.Application.Features.AccountResources.Queries.GetParkingSession;
using ParkingTracker.Backend.Application.Features.CarSharing.Queries.GetCarAnswer;
using ParkingTracker.Contracts.Features.AccountResources;
using ParkingTracker.Contracts.Features.CarSharing;
using Pivot.Framework.Application.Abstractions.Messaging;
using Pivot.Framework.Authentication.Models;

namespace ParkingTracker.ApiService.Features.AccountResources;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The parked car of the signed-in user with its timer (ADR-0043): the read, the conditional write and delete of the session,
///              and the conditional write and delete of its timer. An account has at most one session; ending it deletes it, with its
///              timer. The revision is the strong <c>ETag</c>, with the same preconditions as the card. Limited per account under the
///              <c>profile</c> policy. The account comes from the <c>sub</c> claim.
/// </summary>
[Route("api/v{version:apiVersion}/me/parking-session")]
[ApiVersion(1.0)]
[EnableRateLimiting(RateLimitSettings.ProfilePolicyName)]
[Tags("Parking session")]
public sealed class ParkingSessionController : AccountResourceController
{
	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="ParkingSessionController"/> class.
	/// </summary>
	/// <param name="sender">Sends the queries and commands to their handlers.</param>
	/// <param name="currentUser">The signed-in user of the request.</param>
	public ParkingSessionController(ISender sender, ICurrentUser currentUser)
		: base(sender, currentUser)
	{
	}
	#endregion

	#region Endpoints
	/// <summary>
	/// Reads the parking session of the own account.
	/// </summary>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>200 with the session and its ETag, 304 for a matching If-None-Match, 404 without a session, 401 without a valid access token.</returns>
	[HttpGet]
	[EndpointName("getParkingSession")]
	[EndpointSummary("Get the own parking session")]
	[EndpointDescription("Returns the parked car of the account, or of the shared car it is the second person of (ADR-0058; then without the decision), with its decision as codes and its timer, decrypted. The ETag header is the revision in quotes. An If-None-Match that names the current revision (or *) answers 304 without a body. 404 when no car is parked. Limited per account: 30 requests per minute with a burst of 10.")]
	[ProducesResponseType<ParkingSessionDocument>(StatusCodes.Status200OK, "application/json")]
	[ProducesResponseType(StatusCodes.Status304NotModified)]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError, "application/problem+json")]
	public async Task<IActionResult> Get(CancellationToken cancellationToken)
	{
		if (!TryGetAccount(out var accountId))
		{
			return Unauthorized();
		}

		return AnswerRead(await Sender.Send(new GetParkingSessionQuery(accountId), cancellationToken).ConfigureAwait(false));
	}

	/// <summary>
	/// Says whether the shared car may stand where it is, for its second person.
	/// </summary>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>200 with the answer, never cached; 401; 404 for anyone but the second person, or without a parked car; 503 when it cannot be worked out now.</returns>
	[HttpGet("answer")]
	[EndpointName("getParkingSessionAnswer")]
	[EndpointSummary("Get whether the shared car may stand where it is")]
	[EndpointDescription("Only for the second person of a shared car (ADR-0058). The server runs the decision of the app on the stored position with the owner's card and returns the verdict, the tariff of the street and cautions (Roadworks, RoadworksUnknown, ReservedSpaceNearby): no reason, nothing from the card and nothing about the owner. An owner without a usable card gets the same answer as one with an expired card. 404 CarShare.NotMember for anyone else and while sharing is switched off, 404 ParkingSession.NotFound when no car is parked, 503 CarShare.AnswerUnavailable when a data source the verdict needs is missing or out of date, or the car keeps changing while it is worked out: try again later. Limited per account: 30 requests per minute with a burst of 10.")]
	[ProducesResponseType<CarAnswerResponse>(StatusCodes.Status200OK, "application/json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable, "application/problem+json")]
	public async Task<IActionResult> GetAnswer(CancellationToken cancellationToken)
	{
		if (!TryGetAccount(out var accountId))
		{
			return Unauthorized();
		}

		Response.Headers.CacheControl = "no-store";
		var result = await Sender.Send(new GetCarAnswerQuery(accountId), cancellationToken).ConfigureAwait(false);
		return result.IsFailure ? AnswerFailure(result) : Ok(result.Value);
	}

	/// <summary>
	/// Stores the parking session of the own account, if the write is based on what is stored.
	/// </summary>
	/// <param name="session">The parking session.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>200 with the new revision and ETag; 400 for an invalid session or header; 401; 412 for a stale write; 413; 428 without a precondition.</returns>
	[HttpPut]
	[RequestSizeLimit(MaximumBodyBytes)]
	[EndpointName("putParkingSession")]
	[EndpointSummary("Store the own parking session")]
	[EndpointDescription("Validates and stores the parked car, encrypted. The write must say what it is based on: If-Match with the revision in quotes to replace that revision, or If-None-Match: * to create the session; neither is 428, a malformed value or both together is 400, and a revision that is not the stored one, a create over an existing session or a write that lost a race is 412. After a 412 read the session again and write only when your parkedAt is newer. The decision holds codes, never a sentence. spaceConfirmed says that the driver confirmed the position as the marked space of the car: while occupied spaces are switched on and the account consents (shareOccupiedSpace), that space is then shown to every signed-in user until the car leaves, for at most 72 hours without news. A position that is no published space, or a missing consent, never fails the write: the car is stored and its space is not shown. placeKind is CarParkGuessed when the app thinks that the car is in a car park, CarParkConfirmed when the driver said so, and null or absent on the street; it never comes together with spaceConfirmed, and such a car takes no space. For the second person of a shared car it works on the car of the owner (ADR-0058); 412 also when the share changed while the request waited. A shared car shows no occupied space, and the decision sent by the second person is not kept. Limited per account: 30 requests per minute with a burst of 10.")]
	[ProducesResponseType<ResourceRevisionResponse>(StatusCodes.Status200OK, "application/json")]
	[ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status412PreconditionFailed, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status413PayloadTooLarge, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status428PreconditionRequired, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
	public async Task<IActionResult> Put([FromBody] ParkingSessionDocument session, CancellationToken cancellationToken)
	{
		if (!TryGetAccount(out var accountId))
		{
			return Unauthorized();
		}

		var refusal = ReadCreateOrReplace(out var condition);
		if (refusal is not null)
		{
			return refusal;
		}

		var result = await Sender.Send(new SaveParkingSessionCommand(accountId, session, condition!), cancellationToken).ConfigureAwait(false);
		return result.IsFailure ? AnswerFailure(result) : AnswerRevision(result.Value.Revision);
	}

	/// <summary>
	/// Ends the parking session of the own account, if it is at the revision the caller read.
	/// </summary>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>204 when deleted; 400 for a malformed header; 401; 404 without a session; 412 for a stale revision; 428 without If-Match.</returns>
	[HttpDelete]
	[EndpointName("deleteParkingSession")]
	[EndpointSummary("End the own parking session")]
	[EndpointDescription("Deletes the parked car and its timer when it is at the revision in If-Match. No history is kept, and the occupied space of the car is freed. Without If-Match it is 428, a malformed value is 400, a session that does not exist is 404 and a revision that is not the stored one is 412. For the second person of a shared car it works on the car of the owner (ADR-0058); 412 also when the share changed while the request waited. Limited per account: 30 requests per minute with a burst of 10.")]
	[ProducesResponseType(StatusCodes.Status204NoContent)]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status412PreconditionFailed, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status428PreconditionRequired, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
	public async Task<IActionResult> Delete(CancellationToken cancellationToken)
	{
		if (!TryGetAccount(out var accountId))
		{
			return Unauthorized();
		}

		var refusal = ReadRequiredRevision(1, out var revision);
		if (refusal is not null)
		{
			return refusal;
		}

		var result = await Sender.Send(new DeleteParkingSessionCommand(accountId, revision), cancellationToken).ConfigureAwait(false);
		return result.IsFailure ? AnswerFailure(result) : NoContent();
	}

	/// <summary>
	/// Starts or replaces the timer of the own parking session.
	/// </summary>
	/// <param name="timer">The timer.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>200 with the new revision and ETag; 400 for an invalid timer or header; 401; 404 without a session; 412 for a stale revision; 428 without If-Match.</returns>
	[HttpPut("timer")]
	[EndpointName("putParkingTimer")]
	[EndpointSummary("Start the timer of the own parking session")]
	[EndpointDescription("Sets the timer of the stored parking session when the session is at the revision in If-Match; the rest of the session stays. The timer lasts 5 to 1440 minutes and ends after the parking moment. 404 when no car is parked. For the second person of a shared car it works on the car of the owner (ADR-0058); 412 also when the share changed while the request waited. Limited per account: 30 requests per minute with a burst of 10.")]
	[ProducesResponseType<ResourceRevisionResponse>(StatusCodes.Status200OK, "application/json")]
	[ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status412PreconditionFailed, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status428PreconditionRequired, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
	public Task<IActionResult> PutTimer([FromBody] TimerDocument timer, CancellationToken cancellationToken)
	{
		return ChangeTimerAsync(timer, cancellationToken);
	}

	/// <summary>
	/// Stops the timer of the own parking session.
	/// </summary>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>200 with the new revision and ETag; 400 for a malformed header; 401; 404 without a session; 412 for a stale revision; 428 without If-Match.</returns>
	[HttpDelete("timer")]
	[EndpointName("deleteParkingTimer")]
	[EndpointSummary("Stop the timer of the own parking session")]
	[EndpointDescription("Removes the timer of the stored parking session when the session is at the revision in If-Match; the rest of the session stays. 404 when no car is parked. For the second person of a shared car it works on the car of the owner (ADR-0058); 412 also when the share changed while the request waited. Limited per account: 30 requests per minute with a burst of 10.")]
	[ProducesResponseType<ResourceRevisionResponse>(StatusCodes.Status200OK, "application/json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status412PreconditionFailed, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status428PreconditionRequired, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
	public Task<IActionResult> DeleteTimer(CancellationToken cancellationToken)
	{
		return ChangeTimerAsync(null, cancellationToken);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Sets or removes the timer on the stored session.
	/// </summary>
	/// <param name="timer">The timer, or <see langword="null"/> to remove it.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>The answer.</returns>
	private async Task<IActionResult> ChangeTimerAsync(TimerDocument? timer, CancellationToken cancellationToken)
	{
		if (!TryGetAccount(out var accountId))
		{
			return Unauthorized();
		}

		var refusal = ReadRequiredRevision(1, out var revision);
		if (refusal is not null)
		{
			return refusal;
		}

		var result = await Sender.Send(new ChangeParkingTimerCommand(accountId, revision, timer), cancellationToken).ConfigureAwait(false);
		return result.IsFailure ? AnswerFailure(result) : AnswerRevision(result.Value.Revision);
	}
	#endregion
}
