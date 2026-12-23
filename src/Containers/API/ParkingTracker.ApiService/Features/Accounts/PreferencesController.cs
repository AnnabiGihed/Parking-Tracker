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
	/// <returns>200 with the preferences, each field being null when none is stored; 401 without a valid access token or when the account no longer exists.</returns>
	[HttpGet]
	[EndpointName("getPreferences")]
	[EndpointSummary("Get the own preferences")]
	[EndpointDescription("Returns the preferences of the account: the language (en, fr or nl), the appearance (FollowPhone, Light or Dark), the navigation app (Waze or GoogleMaps), the five map layer switches (each is null when the account never chose it) and the consent to share spot availability: shareAvailability (false until it is given), the notice version and the day of the last consent, which stay after a withdrawal. The separate consent to show the exact space of the parked car to every signed-in user has the same three fields: shareOccupiedSpace, occupiedSpaceNoticeVersion and shareOccupiedSpaceSince. Limited per account: 30 requests per minute with a burst of 10.")]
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
		return HandleResult(result.Map(preferences => new PreferencesDocument(preferences.Language, preferences.Appearance, preferences.NavigationApp, preferences.MapLayers, preferences.ShareAvailability, preferences.AvailabilityNoticeVersion, preferences.ShareAvailabilitySince, preferences.ShowAvailabilityLayer, preferences.ShareOccupiedSpace, preferences.OccupiedSpaceNoticeVersion, preferences.ShareOccupiedSpaceSince)));
	}

	/// <summary>
	/// Stores the preferences of the own account, field by field.
	/// </summary>
	/// <param name="document">The preferences.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>204 when stored; 400 for a value that is not offered; 401 without a valid access token.</returns>
	[HttpPut]
	[EndpointName("putPreferences")]
	[EndpointSummary("Store the own preferences")]
	[EndpointDescription("Stores the preferences of the account field by field: a field that is sent replaces the stored value and a field that is null stays as it is. The language is en, fr or nl (Account.Language.Unsupported otherwise), the appearance FollowPhone, Light or Dark (Account.Appearance.Unsupported), the navigation app Waze or GoogleMaps (Account.NavigationApp.Unsupported); shareAvailability true needs availabilityNoticeVersion, at most 32 characters (Account.AvailabilityNotice.Invalid), false withdraws the consent, and an older app that omits both neither gives nor withdraws it; shareOccupiedSpace true needs the current occupiedSpaceNoticeVersion (Account.OccupiedSpaceNotice.Invalid) and false withdraws the consent and frees the space at once; a body without any field is 400 with Account.Language.Unsupported. The last write wins. Limited per account: 30 requests per minute with a burst of 10.")]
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

		var result = await Sender.Send(new SavePreferencesCommand(accountId, document.Language, document.Appearance, document.NavigationApp, document.MapLayers, document.ShareAvailability, document.AvailabilityNoticeVersion, document.ShowAvailabilityLayer, document.ShareOccupiedSpace, document.OccupiedSpaceNoticeVersion), cancellationToken).ConfigureAwait(false);
		return result.IsSuccess ? NoContent() : HandleFailure(result);
	}
	#endregion
}
