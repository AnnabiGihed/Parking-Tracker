using Asp.Versioning;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using ParkingTracker.ApiService.Features.AccountResources;
using ParkingTracker.ApiService.Features.RateLimiting;
using ParkingTracker.Backend.Application.Features.CarSharing.Commands.CreateCarShareCode;
using ParkingTracker.Backend.Application.Features.CarSharing.Commands.JoinCarShare;
using ParkingTracker.Backend.Application.Features.CarSharing.Commands.StopCarShare;
using ParkingTracker.Backend.Application.Features.CarSharing.Queries.GetCarShare;
using ParkingTracker.Contracts.Features.CarSharing;
using Pivot.Framework.Application.Abstractions.Messaging;
using Pivot.Framework.Authentication.Models;

namespace ParkingTracker.ApiService.Features.CarSharing;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The sharing of the own parked car with a second account (ADR-0058).
/// </summary>
[Route("api/v{version:apiVersion}/me/car-share")]
[ApiVersion(1.0)]
[EnableRateLimiting(RateLimitSettings.ProfilePolicyName)]
[Tags("Shared car")]
public sealed class CarShareController : AccountResourceController
{
	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="CarShareController"/> class.
	/// </summary>
	/// <param name="sender">The mediator.</param>
	/// <param name="currentUser">The signed-in account.</param>
	public CarShareController(ISender sender, ICurrentUser currentUser)
		: base(sender, currentUser)
	{
	}
	#endregion

	#region Endpoints
	/// <summary>
	/// Reads the role of the account.
	/// </summary>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>The role.</returns>
	[HttpGet]
	[EndpointName("getCarShare")]
	[EndpointSummary("Get the own role in a shared car")]
	[EndpointDescription("Returns the role of the account (None, Owner or Member), the day the second person joined and, for an open code, when it expires. Nothing about the other account is returned. While sharing is switched off, only the owner still sees a share; the second person gets None. Limited per account: 30 requests per minute with a burst of 10.")]
	[ProducesResponseType<CarShareResponse>(StatusCodes.Status200OK, "application/json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
	public async Task<IActionResult> Get(CancellationToken cancellationToken)
	{
		if (!TryGetAccount(out var accountId))
		{
			return Unauthorized();
		}

		var result = await Sender.Send(new GetCarShareQuery(accountId), cancellationToken).ConfigureAwait(false);
		Response.Headers.CacheControl = "no-store";
		return result.IsFailure ? AnswerFailure(result) : Ok(result.Value);
	}

	/// <summary>
	/// Makes a code that lets a second account join.
	/// </summary>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>The code.</returns>
	[HttpPost("code")]
	[EnableRateLimiting(RateLimitSettings.CarSharePolicyName)]
	[EndpointName("postCarShareCode")]
	[EndpointSummary("Make a code to share the own car")]
	[EndpointDescription("Makes a code of eight characters, shown as XXXX-XXXX, that one second account can use once within 15 minutes; an earlier code stops working. The server keeps only its hash, so the code is answered once. 404 while sharing is switched off; 409 when the car already has a second person or the account is the second person of another car. Limited per account: 10 codes and joins per hour together.")]
	[ProducesResponseType<CarShareCodeResponse>(StatusCodes.Status200OK, "application/json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
	public async Task<IActionResult> PostCode(CancellationToken cancellationToken)
	{
		if (!TryGetAccount(out var accountId))
		{
			return Unauthorized();
		}

		var result = await Sender.Send(new CreateCarShareCodeCommand(accountId), cancellationToken).ConfigureAwait(false);
		Response.Headers.CacheControl = "no-store";
		return result.IsFailure ? AnswerFailure(result) : Ok(result.Value);
	}

	/// <summary>
	/// Joins the car of the account that made a code.
	/// </summary>
	/// <param name="request">The code.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>The role.</returns>
	[HttpPost("join")]
	[EnableRateLimiting(RateLimitSettings.CarSharePolicyName)]
	[RequestSizeLimit(MaximumBodyBytes)]
	[EndpointName("postCarShareJoin")]
	[EndpointSummary("Join a shared car with a code")]
	[EndpointDescription("Makes the account the second person of the car the code belongs to; it then reads and writes that parking session. Case, spaces and the hyphen of the code do not count. 400 without a code; 404 when the code is unknown, used or expired (not told apart), or while sharing is switched off; 409 for the own code, when the account already uses or shares a car, or while its own car is still saved (delete it and join again; the code stays valid). Limited per account: 10 codes and joins per hour together.")]
	[ProducesResponseType<CarShareResponse>(StatusCodes.Status200OK, "application/json")]
	[ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status413PayloadTooLarge, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
	public async Task<IActionResult> PostJoin([FromBody] JoinCarShareRequest request, CancellationToken cancellationToken)
	{
		if (!TryGetAccount(out var accountId))
		{
			return Unauthorized();
		}

		var result = await Sender.Send(new JoinCarShareCommand(accountId, request.Code), cancellationToken).ConfigureAwait(false);
		Response.Headers.CacheControl = "no-store";
		return result.IsFailure ? AnswerFailure(result) : Ok(result.Value);
	}

	/// <summary>
	/// Ends the sharing.
	/// </summary>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>No content.</returns>
	[HttpDelete]
	[EndpointName("deleteCarShare")]
	[EndpointSummary("Stop sharing the car")]
	[EndpointDescription("Ends the share the account is part of, as owner or as second person, or removes its open code; the parked car stays with the owner. 204 also when there was nothing to end, and also while sharing is switched off; 409 when the share changed while it was being ended. Limited per account: 30 requests per minute with a burst of 10.")]
	[ProducesResponseType(StatusCodes.Status204NoContent)]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
	public async Task<IActionResult> Delete(CancellationToken cancellationToken)
	{
		if (!TryGetAccount(out var accountId))
		{
			return Unauthorized();
		}

		var result = await Sender.Send(new StopCarShareCommand(accountId), cancellationToken).ConfigureAwait(false);
		return result.IsFailure ? AnswerFailure(result) : NoContent();
	}
	#endregion
}
