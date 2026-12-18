using Microsoft.AspNetCore.Authorization;

namespace ParkingTracker.ApiService.Features.Authentication.Admin;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The requirement of the <c>AdminOnly</c> policy that the account of the request is still on the admin allow-list,
///              checked on every request next to the role claim of the token, which is only a hint written at sign-in.
/// </summary>
public sealed class AdminAllowListRequirement : IAuthorizationRequirement
{
}
