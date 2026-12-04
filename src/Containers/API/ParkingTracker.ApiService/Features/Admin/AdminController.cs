using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using ParkingTracker.ApiService.Features.Authentication;
using ParkingTracker.ApiService.Features.RateLimiting;
using Pivot.Framework.Application.Abstractions.Messaging;
using Pivot.Framework.Containers.API.Abstractions;

namespace ParkingTracker.ApiService.Features.Admin;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : What the admin endpoints share (architecture 5.5, 6.2, ADR-0037): the route prefix <c>api/v1/admin</c>, the
///              <c>AdminOnly</c> policy (a signed-in caller with the admin role whose account is still on the allow-list: 401 without
///              a valid access token, 403 for anyone else) and the <c>admin</c> rate limit per account of 60 requests per minute
///              with a burst of 20. The endpoints stay closed to the internet at the proxy until the admin app of S8.
/// </summary>
[Route("api/v{version:apiVersion}/admin")]
[ApiVersion(1.0)]
[Authorize(Policy = AuthenticationExtensions.AdminPolicyName)]
[EnableRateLimiting(RateLimitSettings.AdminPolicyName)]
public abstract class AdminController : ApiController
{
	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="AdminController"/> class.
	/// </summary>
	/// <param name="sender">Sends the queries and commands to their handlers.</param>
	protected AdminController(ISender sender)
		: base(sender)
	{
	}
	#endregion
}
