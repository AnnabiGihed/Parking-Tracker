using System.Text.Json;
using ParkingTracker.Domain.Features.AddressSearch.ValueObjects;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using ParkingTracker.Infrastructure.Features.Shared.Http;
using ParkingTracker.Infrastructure.Upstream.Features.Shared.Http;
using ParkingTracker.Infrastructure.Upstream.Features.Shared.Parsing;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Infrastructure.Features.AddressSearch;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Turns the Photon answer (a GeoJSON collection whose positions are longitude then latitude) into address matches. The
///              label joins the name of the place and the street with its house number without repeating a part; the locality is the
///              postcode and the city. A feature without a readable position is left out, and so is a match whose words repeat an
///              earlier one, because Photon returns every segment of a street as its own result.
/// </summary>
internal static class PhotonSuggestionParser
{
	#region Constants
	/// <summary>
	/// The name of this data in failure messages.
	/// </summary>
	internal const string What = "address suggestions"; // not-user-text: name of the source data in failure messages, logged and never shown
	#endregion

	#region Internal Methods
	/// <summary>
	/// Reads the answer of the suggestions request.
	/// </summary>
	/// <param name="json">Response body of the request.</param>
	/// <returns>The matches in the order the service gave them, each wording once, or a <c>Photon.BadResponse</c> failure when the answer has no <c>features</c> array.</returns>
	internal static Result<IReadOnlyList<AddressMatch>> Parse(string json)
	{
		try
		{
			using var document = JsonDocument.Parse(json);
			var features = JsonValues.Property(document.RootElement, "features");
			if (features.ValueKind != JsonValueKind.Array)
			{
				return Result.Failure<IReadOnlyList<AddressMatch>>(SourceFailures.BadResponse(UpstreamService.Photon, What));
			}

			return Result.Success<IReadOnlyList<AddressMatch>>([.. features.EnumerateArray().Select(ToMatch).OfType<AddressMatch>().DistinctBy(match => match.DisplayName, StringComparer.OrdinalIgnoreCase)]);
		}
		catch (JsonException)
		{
			return Result.Failure<IReadOnlyList<AddressMatch>>(SourceFailures.BadResponse(UpstreamService.Photon, What));
		}
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Converts one feature into a match.
	/// </summary>
	/// <param name="feature">The GeoJSON feature.</param>
	/// <returns>The match, or <see langword="null"/> when its position is missing.</returns>
	private static AddressMatch? ToMatch(JsonElement feature)
	{
		var coordinates = JsonValues.Property(JsonValues.Property(feature, "geometry"), "coordinates");
		if (coordinates.ValueKind != JsonValueKind.Array || coordinates.GetArrayLength() < 2
			|| coordinates[0].ValueKind != JsonValueKind.Number || coordinates[1].ValueKind != JsonValueKind.Number)
		{
			return null;
		}

		var properties = JsonValues.Property(feature, "properties");
		var label = LabelOf(properties);
		var locality = LocalityOf(properties);
		var displayName = string.Join(", ", new[] { label, locality }.OfType<string>());
		return new AddressMatch(new GeoPoint(coordinates[1].GetDouble(), coordinates[0].GetDouble()), displayName.Length == 0 ? null : displayName, label, locality);
	}

	/// <summary>
	/// Builds the first line: the name of the place and the street with its house number, each part once.
	/// </summary>
	/// <param name="properties">The properties of the feature.</param>
	/// <returns>The label, or <see langword="null"/> when the feature has no name and no street.</returns>
	private static string? LabelOf(JsonElement properties)
	{
		var name = JsonValues.Present(properties, "name");
		var street = JsonValues.Present(properties, "street");
		var houseNumber = JsonValues.Present(properties, "housenumber");
		var streetLine = street is null ? null : string.Join(' ', new[] { street, houseNumber }.OfType<string>());

		// Photon repeats the street as the name of a street result, and may repeat the whole line for an address.
		var parts = new[] { name, streetLine }
			.OfType<string>()
			.Distinct(StringComparer.OrdinalIgnoreCase)
			.ToList();
		if (parts.Count == 2 && parts[1].StartsWith(parts[0], StringComparison.OrdinalIgnoreCase))
		{
			parts.RemoveAt(0);
		}

		return parts.Count == 0 ? null : string.Join(", ", parts);
	}

	/// <summary>
	/// Builds the second line: the postcode and the city.
	/// </summary>
	/// <param name="properties">The properties of the feature.</param>
	/// <returns>The locality, or <see langword="null"/> when the feature holds neither.</returns>
	private static string? LocalityOf(JsonElement properties)
	{
		var postcode = JsonValues.Present(properties, "postcode");
		var city = JsonValues.Present(properties, "city") ?? JsonValues.Present(properties, "locality");
		var locality = string.Join(' ', new[] { postcode, city }.OfType<string>());
		return locality.Length == 0 ? null : locality;
	}
	#endregion
}
