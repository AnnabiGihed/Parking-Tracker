using Asp.Versioning;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using ParkingTracker.ApiService.Features.RateLimiting;
using ParkingTracker.Backend.Application.Features.AccountResources.Commands.DeleteCard;
using ParkingTracker.Backend.Application.Features.AccountResources.Commands.SaveCard;
using ParkingTracker.Backend.Application.Features.AccountResources.Queries.GetCard;
using ParkingTracker.Contracts.Features.AccountResources;
using Pivot.Framework.Application.Abstractions.Messaging;
using Pivot.Framework.Authentication.Models;

namespace ParkingTracker.ApiService.Features.AccountResources;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The residents' card of the signed-in user (ADR-0043): the read, the conditional write and the conditional delete. The
///              revision is the strong <c>ETag</c>; a write names what it is based on with <c>If-Match</c> or <c>If-None-Match: *</c>, a
///              delete with <c>If-Match</c>. The first access of an account whose profile was not split yet splits it. Limited per account
///              under the <c>profile</c> policy. The account comes from the <c>sub</c> claim.
/// </summary>
[Route("api/v{version:apiVersion}/me/card")]
[ApiVersion(1.0)]
[EnableRateLimiting(RateLimitSettings.ProfilePolicyName)]
[Tags("Card")]
public sealed class CardController : AccountResourceController
{
	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="CardController"/> class.
	/// </summary>
	/// <param name="sender">Sends the queries and commands to their handlers.</param>
	/// <param name="currentUser">The signed-in user of the request.</param>
	public CardController(ISender sender, ICurrentUser currentUser)
		: base(sender, currentUser)
	{
	}
	#endregion

	#region Endpoints
	/// <summary>
	/// Reads the card of the own account.
	/// </summary>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>200 with the card and its ETag, 304 for a matching If-None-Match, 404 without a card, 401 without a valid access token.</returns>
	[HttpGet]
	[EndpointName("getCard")]
	[EndpointSummary("Get the own residents' card")]
	[EndpointDescription("Returns the residents' card of the account, decrypted. The ETag header is the revision in quotes. An If-None-Match that names the current revision (or *) answers 304 without a body. 404 when the account has no card. A stored card that cannot be decrypted answers 500 without a cause. Limited per account: 30 requests per minute with a burst of 10.")]
	[ProducesResponseType<CardDocument>(StatusCodes.Status200OK, "application/json")]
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

		return AnswerRead(await Sender.Send(new GetCardQuery(accountId), cancellationToken).ConfigureAwait(false));
	}

	/// <summary>
	/// Stores the card of the own account, if the write is based on what is stored.
	/// </summary>
	/// <param name="card">The card.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>200 with the new revision and ETag; 400 for an invalid card or header; 401; 412 for a stale write; 413; 428 without a precondition.</returns>
	[HttpPut]
	[RequestSizeLimit(MaximumBodyBytes)]
	[EndpointName("putCard")]
	[EndpointSummary("Store the own residents' card")]
	[EndpointDescription("Validates and stores the card, encrypted. The write must say what it is based on: If-Match with the revision in quotes to replace that revision, or If-None-Match: * to create the card; neither is 428, a malformed value or both together is 400, and a revision that is not the stored one, a create over an existing card or a write that lost a race is 412 (read the card again, write again). The answer carries the new revision in the body and in the ETag header. Limited per account: 30 requests per minute with a burst of 10.")]
	[ProducesResponseType<ResourceRevisionResponse>(StatusCodes.Status200OK, "application/json")]
	[ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status412PreconditionFailed, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status413PayloadTooLarge, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status428PreconditionRequired, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
	public async Task<IActionResult> Put([FromBody] CardDocument card, CancellationToken cancellationToken)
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

		var result = await Sender.Send(new SaveCardCommand(accountId, card, condition!), cancellationToken).ConfigureAwait(false);
		return result.IsFailure ? AnswerFailure(result) : AnswerRevision(result.Value.Revision);
	}

	/// <summary>
	/// Deletes the card of the own account, if it is at the revision the caller read.
	/// </summary>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>204 when deleted; 400 for a malformed header; 401; 404 without a card; 412 for a stale revision; 428 without If-Match.</returns>
	[HttpDelete]
	[EndpointName("deleteCard")]
	[EndpointSummary("Delete the own residents' card")]
	[EndpointDescription("Deletes the card when it is at the revision in If-Match. Without If-Match it is 428, a malformed value is 400, a card that does not exist is 404 and a revision that is not the stored one is 412. Limited per account: 30 requests per minute with a burst of 10.")]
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

		var result = await Sender.Send(new DeleteCardCommand(accountId, revision), cancellationToken).ConfigureAwait(false);
		return result.IsFailure ? AnswerFailure(result) : NoContent();
	}
	#endregion
}
