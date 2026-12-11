namespace ParkingTracker.AdminWeb.Features.Authentication;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The names of the claims the admin app reads and writes. The cookie holds only the Google subject, the e-mail address,
///              the language of the account and the key of the server-side session: never a token.
/// </summary>
public static class AdminClaims
{
	#region Constants
	/// <summary>
	/// The Google subject, compared raw with the lines of the allow-list.
	/// </summary>
	public const string Subject = "sub";

	/// <summary>
	/// The e-mail address of the account, shown in the header.
	/// </summary>
	public const string Email = "email";

	/// <summary>
	/// The claim of the ID token that says Google verified the e-mail address.
	/// </summary>
	public const string EmailVerified = "email_verified";

	/// <summary>
	/// The random key of the server-side session that holds the API tokens.
	/// </summary>
	public const string SessionId = "pt_sid";

	/// <summary>
	/// The language stored with the account at the API (<c>en</c>, <c>fr</c> or <c>nl</c>), read at sign-in and written again when the admin changes it.
	/// </summary>
	public const string Language = "pt_lang";
	#endregion
}
