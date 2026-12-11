using Asp.Versioning;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using ParkingTracker.ApiService.Features.RateLimiting;
using ParkingTracker.Backend.Application.Features.AccountResources.Commands.DeleteVehicle;
using ParkingTracker.Backend.Application.Features.AccountResources.Commands.SaveVehicle;
using ParkingTracker.Backend.Application.Features.AccountResources.Queries.GetVehicle;
using ParkingTracker.Contracts.Features.AccountResources;
using ParkingTracker.Contracts.Features.Profiles;
using Pivot.Framework.Application.Abstractions.Messaging;
using Pivot.Framework.Authentication.Models;

namespace ParkingTracker.ApiService.Features.AccountResources;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The vehicle of the signed-in user (ADR-0043), kept in the payload of the profile row: the read, the conditional
///              write and the conditional delete. The  revision is the strong <c>ETag</c>; a write names what it is based on with
///              <c>If-Match</c> or <c>If-None-Match: *</c>, a  delete with <c>If-Match</c>. The first access of an account whose
///              profile was not split yet splits it. The revision is the one of the profile row. Limited per account  under the
///              <c>profile</c> policy. The account comes from the <c>sub</c> claim.
/// </summary>
[Route("api/v{version:apiVersion}/me/vehicle")]
[ApiVersion(1.0)]
[EnableRateLimiting(RateLimitSettings.ProfilePolicyName)]
[Tags("Vehicle")]
public sealed class VehicleController : AccountResourceController
{
	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="VehicleController"/> class.
	/// </summary>
	/// <param name="sender">Sends the queries and commands to their handlers.</param>
	/// <param name="currentUser">The signed-in user of the request.</param>
	public VehicleController(ISender sender, ICurrentUser currentUser)
		: base(sender, currentUser)
	{
	}
	#endregion

	#region Endpoints
	/// <summary>
	/// Reads the vehicle of the own account.
	/// </summary>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>200 with the vehicle and its ETag, 304 for a matching If-None-Match, 404 without a vehicle, 401 without a token.</returns>
	[HttpGet]
	[EndpointName("getVehicle")]
	[EndpointSummary("Get the own vehicle")]
	[EndpointDescription("Returns the vehicle of the account, decrypted. The ETag header is the revision in quotes. An If-None-Match that names the current revision (or *) answers 304 without a body. 404 when the account has no vehicle. A stored profile that cannot be decrypted answers 500 without a cause. Limited per account: 30 requests per minute with a burst of 10.")]
	[ProducesResponseType<ProfileVehicleSection>(StatusCodes.Status200OK, "application/json")]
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

		return AnswerRead(await Sender.Send(new GetVehicleQuery(accountId), cancellationToken).ConfigureAwait(false));
	}

	/// <summary>
	/// Stores the vehicle of the own account, if the write is based on what is stored.
	/// </summary>
	/// <param name="vehicle">The vehicle.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>200 with the new revision and ETag; 400 for an invalid vehicle or header; 401; 412 for a stale write; 413; 428 without a precondition.</returns>
	[HttpPut]
	[RequestSizeLimit(MaximumBodyBytes)]
	[EndpointName("putVehicle")]
	[EndpointSummary("Store the own vehicle")]
	[EndpointDescription("Validates and stores the vehicle, encrypted. The write must say what it is based on: If-Match with the revision in quotes to replace that revision, or If-None-Match: * to create the vehicle; neither is 428, a malformed value or both together is 400, and a revision that is not the stored one, a create over an existing vehicle or a write that lost a race is 412 (read the vehicle again, write again). The answer carries the new revision in the body and in the ETag header. Limited per account: 30 requests per minute with a burst of 10.")]
	[ProducesResponseType<ResourceRevisionResponse>(StatusCodes.Status200OK, "application/json")]
	[ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status412PreconditionFailed, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status413PayloadTooLarge, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status428PreconditionRequired, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
	public async Task<IActionResult> Put([FromBody] ProfileVehicleSection vehicle, CancellationToken cancellationToken)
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

		var result = await Sender.Send(new SaveVehicleCommand(accountId, vehicle, condition!), cancellationToken).ConfigureAwait(false);
		return result.IsFailure ? AnswerFailure(result) : AnswerRevision(result.Value.Revision);
	}

	/// <summary>
	/// Deletes the vehicle of the own account, if it is at the revision the caller read.
	/// </summary>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>204 when deleted; 400 for a malformed header; 401; 404 without a vehicle; 412 for a stale revision; 428 without If-Match.</returns>
	[HttpDelete]
	[EndpointName("deleteVehicle")]
	[EndpointSummary("Delete the own vehicle")]
	[EndpointDescription("Deletes the vehicle when it is at the revision in If-Match. Without If-Match it is 428, a malformed value is 400, a vehicle that does not exist is 404 and a revision that is not the stored one is 412. Limited per account: 30 requests per minute with a burst of 10.")]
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

		var result = await Sender.Send(new DeleteVehicleCommand(accountId, revision), cancellationToken).ConfigureAwait(false);
		return result.IsFailure ? AnswerFailure(result) : NoContent();
	}
	#endregion
}
