namespace ParkingTracker.AdminWeb.Features.Authentication.Oidc;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The settings of the Google sign-in of the admin app: the ID and the secret of the confidential Web client (never the
///              Android client of the phone app). The server mounts them as the secret files <c>Authentication__Google__ClientId</c>
///              and <c>Authentication__Google__ClientSecret</c>; locally they come from the user secrets.
/// </summary>
public sealed class GoogleOidcOptions
{
	#region Constants
	/// <summary>
	/// The configuration section of the settings.
	/// </summary>
	public const string SectionName = "Authentication:Google";

	/// <summary>
	/// The address of Google as the issuer of the ID tokens and the owner of the discovery document.
	/// </summary>
	public const string Authority = "https://accounts.google.com";
	#endregion

	#region Properties
	/// <summary>
	/// Gets or sets the client ID of the Web client.
	/// </summary>
	public string? ClientId { get; set; }

	/// <summary>
	/// Gets or sets the client secret of the Web client.
	/// </summary>
	public string? ClientSecret { get; set; }
	#endregion
}
