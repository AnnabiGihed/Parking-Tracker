using Asp.Versioning;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using ParkingTracker.ApiService.Features.RateLimiting;
using ParkingTracker.Backend.Application.Features.Accounts.Commands.SavePreferences;
using ParkingTracker.Backend.Application.Features.Accounts.Queries.GetPreferences;
using ParkingTracker.Contracts.Features.Accounts;
using Pivot.Framework.Application.Abstractions.Messaging;
using Pivot.Framework.Authentication.Models;
using Pivot.Framework.Containers.API.Abstractions;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.ApiService.Features.Accounts;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The preferences of the signed-in user (ADR-0044): the language the app and the API answers use. The read answers 200
///              with a null language when nothing is stored; the write replaces what is stored and answers 204, the last write
///              winning because there is one field and no revision. It needs a valid access token (the fallback policy of the host) and
///              is limited per account under the same <c>profile</c> policy as the profile. The account comes from the <c>sub</c>
///              claim, never from the request.
/// </summary>
[Route("api/v{version:apiVersion}/me/preferences")]
[ApiVersion(1.0)]
[EnableRateLimiting(RateLimitSettings.ProfilePolicyName)]
[Tags("Preferences")]
public sealed class PreferencesController : ApiController
{
	#region Fields
	/// <summary>
	/// The signed-in user of the request.
	/// </summary>
	private readonly ICurrentUser currentUser;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="PreferencesController"/> class.
	/// </summary>
	/// <param name="sender">Sends the queries and commands to their handlers.</param>
	/// <param name="currentUser">The signed-in user of the request.</param>
	public PreferencesController(ISender sender, ICurrentUser currentUser)
		: base(sender)
	{
		this.currentUser = currentUser;
	}
	#endregion

	#region Endpoints
	/// <summary>
	/// Reads the preferences of the own account.
	/// </summary>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>200 with the preferences, the language being null when none is stored; 401 without a valid access token or when the account no longer exists.</returns>
	[HttpGet]
	[EndpointName("getPreferences")]
	[EndpointSummary("Get the own preferences")]
	[EndpointDescription("Returns the preferences of the account: the language (en, fr or nl), or null when the account never chose one. Limited per account: 30 requests per minute with a burst of 10.")]
	[ProducesResponseType<PreferencesDocument>(StatusCodes.Status200OK, "application/json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
	public async Task<IActionResult> Get(CancellationToken cancellationToken)
	{
		if (currentUser.UserId is not { } accountId)
		{
			return Unauthorized();
		}

		var result = await Sender.Send(new GetPreferencesQuery(accountId), cancellationToken).ConfigureAwait(false);
		return HandleResult(result.Map(preferences => new PreferencesDocument(preferences.Language)));
	}

	/// <summary>
	/// Stores the preferences of the own account, replacing what is stored.
	/// </summary>
	/// <param name="document">The preferences.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>204 when stored; 400 for a language that is not offered; 401 without a valid access token.</returns>
	[HttpPut]
	[EndpointName("putPreferences")]
	[EndpointSummary("Store the own preferences")]
	[EndpointDescription("Stores the language (en, fr or nl) of the account. Any other value is 400 with the code Account.Language.Unsupported. The write replaces what is stored and the last write wins. Limited per account: 30 requests per minute with a burst of 10.")]
	[ProducesResponseType(StatusCodes.Status204NoContent)]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
	public async Task<IActionResult> Put([FromBody] PreferencesDocument document, CancellationToken cancellationToken)
	{
		if (currentUser.UserId is not { } accountId)
		{
			return Unauthorized();
		}

		var result = await Sender.Send(new SavePreferencesCommand(accountId, document.Language), cancellationToken).ConfigureAwait(false);
		return result.IsSuccess ? NoContent() : HandleFailure(result);
	}
	#endregion
}
