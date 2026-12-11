using Asp.Versioning;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using ParkingTracker.ApiService.Features.RateLimiting;
using ParkingTracker.Backend.Application.Features.AccountResources.Commands.ChangePlaces;
using ParkingTracker.Backend.Application.Features.AccountResources.Queries.GetPlaces;
using ParkingTracker.Backend.Application.Features.AccountResources.Services;
using ParkingTracker.Contracts.Features.AccountResources;
using Pivot.Framework.Application.Abstractions.Messaging;
using Pivot.Framework.Authentication.Models;

namespace ParkingTracker.ApiService.Features.AccountResources;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The saved places of the signed-in user (ADR-0043): the read of the whole document and the change of one place at a time,
///              the home, the work place or a favourite. Every write carries <c>If-Match</c> with the revision of the places document, 0 for
///              an account without a row, and the server applies the change on the current document, so a write never replaces the list.
///              The server creates the identifier of a favourite. The first access of an account whose profile was not split yet splits
///              it. Limited per account under the <c>profile</c> policy. The account comes from the <c>sub</c> claim.
/// </summary>
[Route("api/v{version:apiVersion}/me/places")]
[ApiVersion(1.0)]
[EnableRateLimiting(RateLimitSettings.ProfilePolicyName)]
[Tags("Places")]
public sealed class PlacesController : AccountResourceController
{
	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="PlacesController"/> class.
	/// </summary>
	/// <param name="sender">Sends the queries and commands to their handlers.</param>
	/// <param name="currentUser">The signed-in user of the request.</param>
	public PlacesController(ISender sender, ICurrentUser currentUser)
		: base(sender, currentUser)
	{
	}
	#endregion

	#region Endpoints
	/// <summary>
	/// Reads the saved places of the own account.
	/// </summary>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>200 with the places and their ETag (revision 0 and empty places for an account without a row), 304 for a matching If-None-Match, 401 without a valid access token.</returns>
	[HttpGet]
	[EndpointName("getPlaces")]
	[EndpointSummary("Get the own saved places")]
	[EndpointDescription("Returns the home, the work place and the favourites of the account, decrypted. The ETag header is the revision of the document in quotes; an account without a row has empty places at revision 0. An If-None-Match that names the current revision (or *) answers 304 without a body. Limited per account: 30 requests per minute with a burst of 10.")]
	[ProducesResponseType<PlacesDocument>(StatusCodes.Status200OK, "application/json")]
	[ProducesResponseType(StatusCodes.Status304NotModified)]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError, "application/problem+json")]
	public async Task<IActionResult> Get(CancellationToken cancellationToken)
	{
		if (!TryGetAccount(out var accountId))
		{
			return Unauthorized();
		}

		return AnswerRead(await Sender.Send(new GetPlacesQuery(accountId), cancellationToken).ConfigureAwait(false));
	}

	/// <summary>
	/// Sets the home of the own account.
	/// </summary>
	/// <param name="place">The home.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>The answer of a change of the places.</returns>
	[HttpPut("home")]
	[EndpointName("putHome")]
	[EndpointSummary("Set the own home")]
	[EndpointDescription("Sets the home on the current places when the document is at the revision in If-Match (0 for an account without a row). Coordinates lie in the Brussels region. Without If-Match it is 428, a malformed value is 400 and a revision that is not the stored one is 412. Limited per account: 30 requests per minute with a burst of 10.")]
	[ProducesResponseType<ResourceRevisionResponse>(StatusCodes.Status200OK, "application/json")]
	[ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status412PreconditionFailed, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status428PreconditionRequired, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
	public Task<IActionResult> PutHome([FromBody] PlaceDocument place, CancellationToken cancellationToken)
	{
		return ChangeAsync(new PlacesChange.SetHome(place), cancellationToken);
	}

	/// <summary>
	/// Removes the home of the own account.
	/// </summary>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>The answer of a change of the places.</returns>
	[HttpDelete("home")]
	[EndpointName("deleteHome")]
	[EndpointSummary("Remove the own home")]
	[EndpointDescription("Removes the home from the current places when the document is at the revision in If-Match. Without If-Match it is 428, a malformed value is 400 and a revision that is not the stored one is 412. Limited per account: 30 requests per minute with a burst of 10.")]
	[ProducesResponseType<ResourceRevisionResponse>(StatusCodes.Status200OK, "application/json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status412PreconditionFailed, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status428PreconditionRequired, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
	public Task<IActionResult> DeleteHome(CancellationToken cancellationToken)
	{
		return ChangeAsync(new PlacesChange.ClearHome(), cancellationToken);
	}

	/// <summary>
	/// Sets the work place of the own account.
	/// </summary>
	/// <param name="place">The work place.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>The answer of a change of the places.</returns>
	[HttpPut("work")]
	[EndpointName("putWork")]
	[EndpointSummary("Set the own work place")]
	[EndpointDescription("Sets the work place on the current places when the document is at the revision in If-Match (0 for an account without a row). Coordinates lie in the Brussels region. Without If-Match it is 428, a malformed value is 400 and a revision that is not the stored one is 412. Limited per account: 30 requests per minute with a burst of 10.")]
	[ProducesResponseType<ResourceRevisionResponse>(StatusCodes.Status200OK, "application/json")]
	[ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status412PreconditionFailed, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status428PreconditionRequired, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
	public Task<IActionResult> PutWork([FromBody] PlaceDocument place, CancellationToken cancellationToken)
	{
		return ChangeAsync(new PlacesChange.SetWork(place), cancellationToken);
	}

	/// <summary>
	/// Removes the work place of the own account.
	/// </summary>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>The answer of a change of the places.</returns>
	[HttpDelete("work")]
	[EndpointName("deleteWork")]
	[EndpointSummary("Remove the own work place")]
	[EndpointDescription("Removes the work place from the current places when the document is at the revision in If-Match. Without If-Match it is 428, a malformed value is 400 and a revision that is not the stored one is 412. Limited per account: 30 requests per minute with a burst of 10.")]
	[ProducesResponseType<ResourceRevisionResponse>(StatusCodes.Status200OK, "application/json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status412PreconditionFailed, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status428PreconditionRequired, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
	public Task<IActionResult> DeleteWork(CancellationToken cancellationToken)
	{
		return ChangeAsync(new PlacesChange.ClearWork(), cancellationToken);
	}

	/// <summary>
	/// Adds a favourite place to the own account.
	/// </summary>
	/// <param name="place">The favourite.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>201 with the identifier and the revision; the refusals of a change of the places; 400 when the favourites are full.</returns>
	[HttpPost("favourites")]
	[EndpointName("addFavourite")]
	[EndpointSummary("Add a favourite place")]
	[EndpointDescription("Adds a favourite to the current places when the document is at the revision in If-Match (0 for an account without a row); the server creates its identifier. At most 50 favourites: more is 400 with the code Places.Favourites.TooMany. Without If-Match it is 428, a malformed value is 400 and a revision that is not the stored one is 412. Limited per account: 30 requests per minute with a burst of 10.")]
	[ProducesResponseType<FavouriteCreatedResponse>(StatusCodes.Status201Created, "application/json")]
	[ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status412PreconditionFailed, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status428PreconditionRequired, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
	public async Task<IActionResult> AddFavourite([FromBody] PlaceDocument place, CancellationToken cancellationToken)
	{
		var (refusal, response) = await SendChangeAsync(new PlacesChange.AddFavourite(place), cancellationToken).ConfigureAwait(false);
		if (refusal is not null)
		{
			return refusal;
		}

		SetEntityTag(response!.Revision);
		return StatusCode(StatusCodes.Status201Created, new FavouriteCreatedResponse(response.CreatedId!.Value, response.Revision));
	}

	/// <summary>
	/// Replaces a favourite place of the own account.
	/// </summary>
	/// <param name="id">The identifier of the favourite.</param>
	/// <param name="place">The new content.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>The answer of a change of the places; 404 for a favourite that is not there.</returns>
	[HttpPut("favourites/{id:guid}")]
	[EndpointName("putFavourite")]
	[EndpointSummary("Replace a favourite place")]
	[EndpointDescription("Replaces one favourite on the current places when the document is at the revision in If-Match; it keeps its identifier and position. 404 for a favourite that is not there. Without If-Match it is 428, a malformed value is 400 and a revision that is not the stored one is 412. Limited per account: 30 requests per minute with a burst of 10.")]
	[ProducesResponseType<ResourceRevisionResponse>(StatusCodes.Status200OK, "application/json")]
	[ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status412PreconditionFailed, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status428PreconditionRequired, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
	public Task<IActionResult> PutFavourite(Guid id, [FromBody] PlaceDocument place, CancellationToken cancellationToken)
	{
		return ChangeAsync(new PlacesChange.ReplaceFavourite(id, place), cancellationToken);
	}

	/// <summary>
	/// Removes a favourite place of the own account.
	/// </summary>
	/// <param name="id">The identifier of the favourite.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>The answer of a change of the places; 404 for a favourite that is not there.</returns>
	[HttpDelete("favourites/{id:guid}")]
	[EndpointName("deleteFavourite")]
	[EndpointSummary("Remove a favourite place")]
	[EndpointDescription("Removes one favourite from the current places when the document is at the revision in If-Match. 404 for a favourite that is not there. Without If-Match it is 428, a malformed value is 400 and a revision that is not the stored one is 412. Limited per account: 30 requests per minute with a burst of 10.")]
	[ProducesResponseType<ResourceRevisionResponse>(StatusCodes.Status200OK, "application/json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status412PreconditionFailed, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status428PreconditionRequired, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
	public Task<IActionResult> DeleteFavourite(Guid id, CancellationToken cancellationToken)
	{
		return ChangeAsync(new PlacesChange.RemoveFavourite(id), cancellationToken);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Applies a change and answers with the new revision.
	/// </summary>
	/// <param name="change">The change.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>200 with the revision, or the refusal.</returns>
	private async Task<IActionResult> ChangeAsync(PlacesChange change, CancellationToken cancellationToken)
	{
		var (refusal, response) = await SendChangeAsync(change, cancellationToken).ConfigureAwait(false);
		return refusal ?? AnswerRevision(response!.Revision);
	}

	/// <summary>
	/// Reads the precondition, sends the change and maps a failure.
	/// </summary>
	/// <param name="change">The change.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>The refusal to answer, or the response of the handler.</returns>
	private async Task<(IActionResult? Refusal, ChangePlacesResponse? Response)> SendChangeAsync(PlacesChange change, CancellationToken cancellationToken)
	{
		if (!TryGetAccount(out var accountId))
		{
			return (Unauthorized(), null);
		}

		var refusal = ReadRequiredRevision(0, out var revision);
		if (refusal is not null)
		{
			return (refusal, null);
		}

		var result = await Sender.Send(new ChangePlacesCommand(accountId, revision, change), cancellationToken).ConfigureAwait(false);
		return result.IsFailure ? (AnswerFailure(result), null) : (null, result.Value);
	}
	#endregion
}
