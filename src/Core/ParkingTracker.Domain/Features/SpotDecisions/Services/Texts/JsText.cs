namespace ParkingTracker.Domain.Features.SpotDecisions.Services.Texts;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : The number helper that reproduces how the first version of the app rounded the distances in its sentences.
/// </summary>
internal static class JsText
{
	#region Internal Methods
	/// <summary>
	/// Rounds half up, as the first version did, where <see cref="Math.Round(double)"/> rounds half to even.
	/// </summary>
	/// <param name="value">Number to round.</param>
	/// <returns>The rounded value as a whole number.</returns>
	internal static long Round(double value) => (long)Math.Floor(value + 0.5);
	#endregion
}
