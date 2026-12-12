using ParkingTracker.Application.Features.Accounts.Abstractions;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.ViewModels.Features.AccountResources;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Turns the failure of a call to the server into what the user is told (ADR-0043 section 5): "No connection" when the server could
///              not be reached, "Server unavailable" when it answered with an error, so that the two are never mixed up.
/// </summary>
internal static class AccountFailures
{
	#region Public Methods
	/// <summary>
	/// Gives the error to show when an edit could not be stored.
	/// </summary>
	/// <param name="error">The failure of the call.</param>
	/// <returns>"No connection, not saved" for a lost connection, "Server unavailable, not saved" for a server error, otherwise the error itself.</returns>
	public static Error NotSaved(Error error)
	{
		if (Is(error, AccountErrors.NetworkCode))
		{
			return AccountErrors.OfflineNotSaved();
		}

		return Is(error, AccountErrors.ServerCode) ? AccountErrors.ServerNotSaved() : error;
	}

	/// <summary>
	/// Gives the error to show when a value could not be loaded and no copy is held.
	/// </summary>
	/// <param name="error">The failure of the call.</param>
	/// <returns>The "not loaded" error for a lost connection, the "server unavailable" one for a server error, otherwise <see langword="null"/> so that the caller names the value.</returns>
	public static Error? NotLoaded(Error error)
	{
		if (Is(error, AccountErrors.NetworkCode))
		{
			return AccountErrors.NotLoaded();
		}

		return Is(error, AccountErrors.ServerCode) ? AccountErrors.ServerNotLoaded() : null;
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Tells whether an error has a code.
	/// </summary>
	/// <param name="error">The error.</param>
	/// <param name="code">The code.</param>
	/// <returns><see langword="true"/> when the codes are equal.</returns>
	private static bool Is(Error error, string code) => string.Equals(error.Code, code, StringComparison.Ordinal);
	#endregion
}
