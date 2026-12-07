using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Domain.Features.SpotDecisions.Errors;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The errors of the free-spot search; each code is stable and dotted.
/// </summary>
public static class SpotSearchErrors
{
	#region Constants
	/// <summary>
	/// The code of <see cref="Unavailable"/>, so that a caller can tell an expected state from a failure.
	/// </summary>
	public const string UnavailableCode = "SpotSearch.Unavailable";
	#endregion

	#region Factory Methods
	/// <summary>
	/// Builds the error of a search that cannot run, for example because the card is missing or expired or a street list has a problem.
	/// </summary>
	/// <param name="reason">The sentence that tells the user why and what to do.</param>
	/// <returns>The error, whose message is the reason.</returns>
	public static Error Unavailable(string reason) => new(UnavailableCode, reason);
	#endregion
}
