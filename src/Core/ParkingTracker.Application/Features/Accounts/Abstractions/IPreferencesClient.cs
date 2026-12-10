using ParkingTracker.Contracts.Features.Accounts;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Application.Features.Accounts.Abstractions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Port to the preferences endpoint of the API (ADR-0044), called as the signed-in user: the language of the account. A failed
///              <see cref="Result"/> means the call did not succeed: <c>Account.Network</c> (offline, timeout), <c>Account.NotSignedIn</c>
///              (the session is gone), <c>Account.Refused</c> (the server refused the value) or <c>Account.Server</c> (any other status).
/// </summary>
public interface IPreferencesClient
{
	#region Methods
	/// <summary>
	/// Reads the preferences of the account.
	/// </summary>
	/// <param name="cancellationToken">Cancels the call.</param>
	/// <returns>A task with the preferences, whose language is <see langword="null"/> when the account never chose one, or the failure of the call.</returns>
	Task<Result<PreferencesDocument>> GetAsync(CancellationToken cancellationToken = default);

	/// <summary>
	/// Stores the preferences of the account, replacing what is stored.
	/// </summary>
	/// <param name="document">The preferences to store.</param>
	/// <param name="cancellationToken">Cancels the call.</param>
	/// <returns>A task with a success when the server stored them, or the failure of the call.</returns>
	Task<Result> SaveAsync(PreferencesDocument document, CancellationToken cancellationToken = default);
	#endregion
}
