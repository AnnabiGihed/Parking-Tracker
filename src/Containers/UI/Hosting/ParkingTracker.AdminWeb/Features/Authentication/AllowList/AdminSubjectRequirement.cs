using Microsoft.AspNetCore.Authorization;

namespace ParkingTracker.AdminWeb.Features.Authentication.AllowList;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The requirement of the policy <c>AdminOnly</c>: the user's <c>sub</c> claim is on the allow-list. The policy is also the
///              fallback policy, so every endpoint, the Blazor hub and the dashboard at /jobs included, needs it unless it says otherwise.
/// </summary>
public sealed class AdminSubjectRequirement : IAuthorizationRequirement
{
}
