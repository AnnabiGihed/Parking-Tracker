using ParkingTracker.Application.Resources;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Application.Features.Accounts.Abstractions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : The failures of signing in and of the calls made as a signed-in user (ADR-0014, ADR-0015). Each has a stable code, so that
///              the code can tell them apart, and a message in plain words, in the language of the screen (the <c>AccountErrorTexts</c> files), so that a screen can show it as it is. The three
///              Google failures are distinct because the user does something different about each: nothing for a cancel, adds an account
///              for a missing one, and nothing at all for an unavailable one.
/// </summary>
public static class AccountErrors
{
	#region Constants
	/// <summary>
	/// The user left the Google account chooser without choosing an account.
	/// </summary>
	public const string CancelledCode = "Account.SignIn.Cancelled";

	/// <summary>
	/// The phone has no Google account to sign in with.
	/// </summary>
	public const string NoAccountCode = "Account.SignIn.NoAccount";

	/// <summary>
	/// Google sign-in cannot be used in this build or on this phone.
	/// </summary>
	public const string UnavailableCode = "Account.SignIn.Unavailable";

	/// <summary>
	/// There is no session, or the server refused it and the refresh token: the user is signed out.
	/// </summary>
	public const string NotSignedInCode = "Account.NotSignedIn";

	/// <summary>
	/// The server could not be reached, or the connection broke; the session is kept.
	/// </summary>
	public const string NetworkCode = "Account.Network";

	/// <summary>
	/// The server refused the request, for example the Google ID token.
	/// </summary>
	public const string RefusedCode = "Account.Refused";

	/// <summary>
	/// The server answered with an error or with something the app cannot read; the session is kept.
	/// </summary>
	public const string ServerCode = "Account.Server";

	/// <summary>
	/// The sign-in worked, but the phone could not tell which account its saved data belongs to, so the new account was signed out again.
	/// </summary>
	public const string OwnerUnknownCode = "Account.OwnerUnknown";

	/// <summary>
	/// The API cannot give the reference data; the decision that needs it is CAN'T VERIFY.
	/// </summary>
	public const string ReferenceDataUnavailableCode = "ReferenceData.Unavailable";

	/// <summary>
	/// The phone is offline and refuses to change a value of the account, because no write is queued for it (ADR-0043 section 5).
	/// </summary>
	public const string OfflineNotSavedCode = "Account.Offline.NotSaved";

	/// <summary>
	/// The phone is offline and has not loaded the value yet in this process.
	/// </summary>
	public const string NotLoadedCode = "Account.Offline.NotLoaded";

	/// <summary>
	/// The code of an edit that is refused because the server failed.
	/// </summary>
	public const string ServerNotSavedCode = "Account.Server.NotSaved";

	/// <summary>
	/// The code of a value that could not be loaded because the server failed.
	/// </summary>
	public const string ServerNotLoadedCode = "Account.Server.NotLoaded";

	/// <summary>
	/// The server answered 409 <c>profile-moved</c>: the profile document was split into the resources of the account.
	/// </summary>
	public const string ProfileMovedCode = "Account.ProfileMoved";

	/// <summary>
	/// The move of the data of the phone to the server keeps failing for a permanent reason.
	/// </summary>
	public const string MoveFailedCode = "Account.MoveFailed";
	#endregion

	#region Public Methods
	/// <summary>
	/// Builds the failure for a sign-in that was undone because the owner of the data on the phone could not be checked.
	/// </summary>
	/// <returns>The error with the code <see cref="OwnerUnknownCode"/>.</returns>
	public static Error OwnerUnknown() => new(OwnerUnknownCode, AccountErrorTexts.OwnerUnknown);

	/// <summary>
	/// Builds the failure for a user who left the account chooser.
	/// </summary>
	/// <returns>The error with the code <see cref="CancelledCode"/>.</returns>
	public static Error Cancelled() => new(CancelledCode, AccountErrorTexts.Cancelled);

	/// <summary>
	/// Builds the failure for a phone without a Google account.
	/// </summary>
	/// <returns>The error with the code <see cref="NoAccountCode"/>.</returns>
	public static Error NoAccount() => new(NoAccountCode, AccountErrorTexts.NoAccount);

	/// <summary>
	/// Builds the failure for Google sign-in that cannot be used.
	/// </summary>
	/// <returns>The error with the code <see cref="UnavailableCode"/>.</returns>
	public static Error Unavailable() => new(UnavailableCode, AccountErrorTexts.Unavailable);

	/// <summary>
	/// Builds the failure for a user who is not signed in.
	/// </summary>
	/// <returns>The error with the code <see cref="NotSignedInCode"/>.</returns>
	public static Error NotSignedIn() => new(NotSignedInCode, AccountErrorTexts.NotSignedIn);

	/// <summary>
	/// Builds the failure for a server that could not be reached.
	/// </summary>
	/// <returns>The error with the code <see cref="NetworkCode"/>.</returns>
	public static Error Network() => new(NetworkCode, AccountErrorTexts.Network);

	/// <summary>
	/// Builds the failure for a request the server refused.
	/// </summary>
	/// <returns>The error with the code <see cref="RefusedCode"/>.</returns>
	public static Error Refused() => new(RefusedCode, AccountErrorTexts.Refused);

	/// <summary>
	/// Builds the failure for a server that answered with an error.
	/// </summary>
	/// <returns>The error with the code <see cref="ServerCode"/>.</returns>
	public static Error Server() => new(ServerCode, AccountErrorTexts.Server);

	/// <summary>
	/// Builds the failure for reference data that the API cannot give.
	/// </summary>
	/// <returns>The error with the code <see cref="ReferenceDataUnavailableCode"/>.</returns>
	public static Error ReferenceDataUnavailable() => new(ReferenceDataUnavailableCode, AccountErrorTexts.ReferenceDataUnavailable);

	/// <summary>
	/// Builds the failure for an edit that is refused while the phone is offline.
	/// </summary>
	/// <returns>The error with the code <see cref="OfflineNotSavedCode"/>.</returns>
	public static Error OfflineNotSaved() => new(OfflineNotSavedCode, AccountErrorTexts.NoConnectionNotSaved);

	/// <summary>
	/// Builds the failure for a value that was never loaded in this process while the phone is offline.
	/// </summary>
	/// <returns>The error with the code <see cref="NotLoadedCode"/>.</returns>
	public static Error NotLoaded() => new(NotLoadedCode, AccountErrorTexts.NotLoaded);

	/// <summary>
	/// Builds the error of an edit that the server could not store.
	/// </summary>
	/// <returns>The error with the code <see cref="ServerNotSavedCode"/>.</returns>
	public static Error ServerNotSaved() => new(ServerNotSavedCode, AccountErrorTexts.ServerNotSaved);

	/// <summary>
	/// Builds the error of a value that could not be loaded because the server failed.
	/// </summary>
	/// <returns>The error with the code <see cref="ServerNotLoadedCode"/>.</returns>
	public static Error ServerNotLoaded() => new(ServerNotLoadedCode, AccountErrorTexts.ServerNotLoaded);

	/// <summary>
	/// Builds the failure for a write that the server refused because the profile was moved.
	/// </summary>
	/// <returns>The error with the code <see cref="ProfileMovedCode"/>.</returns>
	public static Error ProfileMoved() => new(ProfileMovedCode, AccountErrorTexts.ProfileMoved);

	/// <summary>
	/// Builds the failure for a move that keeps failing for a permanent reason.
	/// </summary>
	/// <returns>The error with the code <see cref="MoveFailedCode"/>.</returns>
	public static Error MoveFailed() => new(MoveFailedCode, AccountErrorTexts.MoveFailed);
	#endregion
}
