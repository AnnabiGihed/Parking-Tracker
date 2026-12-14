namespace ParkingTracker.ViewModels.Features.Language;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The one rule that joins the language of the phone to the language of the account (ADR-0044, section 3), for the moments that
///              ask for it without caring about the screen: the end of a sign-in, the start of the app, its return to the front and the
///              return of the network.
/// </summary>
public interface ILanguageSync
{
	#region Methods
	/// <summary>
	/// Reads the language of the account and settles the difference with the phone: an account without a language receives the one of the
	/// phone, a different language of the account replaces the one of the phone (the server wins). Nothing happens while the phone is
	/// offline, before the signed-in account is verified as the phone's owner (as for the profile sync, so a session the server refuses
	/// is not ended by this call) or while the user is changing the language; a failure leaves the phone as it is.
	/// </summary>
	/// <param name="cancellationToken">A token to cancel the operation.</param>
	/// <returns>A task that completes when the language was settled or the attempt ended.</returns>
	Task SyncAsync(CancellationToken cancellationToken = default);

	/// <summary>
	/// Starts <see cref="SyncAsync"/> without waiting for it, for a caller that must be neither slowed nor broken by it: a failure is
	/// logged, and the next start, return to the front or return of the network settles the language again.
	/// </summary>
	void RequestSync();
	#endregion
}
