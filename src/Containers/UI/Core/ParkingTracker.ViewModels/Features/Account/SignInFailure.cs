namespace ParkingTracker.ViewModels.Features.Account;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Why the last attempt to sign in did not end in a session, as the sign-in screen tells it.
/// </summary>
public enum SignInFailure
{
	/// <summary>
	/// Nothing failed.
	/// </summary>
	None = 0,

	/// <summary>
	/// Google sign-in cannot run: the build has no Google client or the phone has no Google Play services.
	/// </summary>
	PlayServicesUnavailable = 1,

	/// <summary>
	/// The server could not be reached.
	/// </summary>
	NoNetwork = 2,

	/// <summary>
	/// The user closed the account chooser.
	/// </summary>
	Cancelled = 3,

	/// <summary>
	/// The phone has no Google account to choose.
	/// </summary>
	NoGoogleAccount = 4,

	/// <summary>
	/// The server refused the sign-in.
	/// </summary>
	Refused = 5,

	/// <summary>
	/// Any other failure, including one of the secure storage of the phone.
	/// </summary>
	Failed = 6,

	/// <summary>
	/// The sign-in worked, but the phone could not check which account its saved data belongs to, so it was undone.
	/// </summary>
	OwnerUnknown = 7,
}
