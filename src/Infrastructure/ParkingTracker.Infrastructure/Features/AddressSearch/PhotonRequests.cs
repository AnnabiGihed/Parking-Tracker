using System.Globalization;

namespace ParkingTracker.Infrastructure.Features.AddressSearch;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Builds the request address of the Photon address suggestions, in French and limited to the box of the Brussels-Capital
///              Region. No position of the user is sent, only the typed text.
/// </summary>
internal static class PhotonRequests
{
	#region Constants
	/// <summary>
	/// The box of the Brussels-Capital Region as Photon reads it (west, south, east, north); the same box as the <c>viewbox</c> of
	/// <see cref="NominatimRequests"/>, whose order is west, north, east, south.
	/// </summary>
	private const string BrusselsBox = "4.24,50.76,4.48,50.92";

	/// <summary>
	/// The komoot Photon search service.
	/// </summary>
	internal const string PhotonSearch = "https://photon.komoot.io/api/";
	#endregion

	#region Internal Methods
	/// <summary>
	/// Builds the request for the suggestions of a partial text.
	/// </summary>
	/// <param name="text">What the user typed so far.</param>
	/// <param name="limit">The most suggestions to return.</param>
	/// <returns>Request address of the suggestions.</returns>
	internal static string Suggestions(string text, int limit)
	{
		return $"{PhotonSearch}?q={Uri.EscapeDataString(text)}&limit={limit.ToString(CultureInfo.InvariantCulture)}&lang=fr&bbox={BrusselsBox}";
	}
	#endregion
}
