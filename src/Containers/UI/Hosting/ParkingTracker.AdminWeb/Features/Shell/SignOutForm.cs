namespace ParkingTracker.AdminWeb.Features.Shell;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : What the sign-out form of the layout needs to post to <c>/signout</c>: the name of the antiforgery field and its token.
/// </summary>
/// <param name="FieldName">The name of the hidden form field.</param>
/// <param name="Token">The antiforgery request token.</param>
public sealed record SignOutForm(string FieldName, string Token);
