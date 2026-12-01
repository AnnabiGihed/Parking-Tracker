using System.Globalization;
using ParkingTracker.Application.Features.AddressSearch.Queries.SearchAddress;

namespace ParkingTracker.Infrastructure.Features.AddressSearch;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Builds the request address of the Nominatim address search, which stays on the phone side because its default limit
///              comes from the phone Application query.
/// </summary>
internal static class NominatimRequests
{
	#region Constants
	/// <summary>
	/// The OpenStreetMap Nominatim search service.
	/// </summary>
	internal const string NominatimSearch = "https://nominatim.openstreetmap.org/search";
	#endregion

	#region Internal Methods
	/// <summary>
	/// Builds the request for an address search limited to Belgium and the box of the Brussels-Capital Region, with the details
	/// of each address (road, house number, postcode, municipality) that the list of matches shows.
	/// </summary>
	/// <param name="text">What the user typed.</param>
	/// <param name="limit">The most matches to return.</param>
	/// <returns>Request address of the search.</returns>
	internal static string AddressSearch(string text, int limit = SearchAddressQuery.DefaultLimit)
	{
		return $"{NominatimSearch}?format=jsonv2&addressdetails=1&limit={limit.ToString(CultureInfo.InvariantCulture)}&countrycodes=be&viewbox=4.24,50.92,4.48,50.76&bounded=1&q={Uri.EscapeDataString(text)}";
	}
	#endregion
}
