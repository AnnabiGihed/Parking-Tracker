using ParkingTracker.Domain.Features.Shared.Services.Geo;
using ParkingTracker.Domain.Features.Zones.ValueObjects;
using ParkingTracker.Infrastructure.Upstream.Features.Shared.Http;
using ParkingTracker.Infrastructure.Upstream.Features.Shared.Parsing;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Infrastructure.Upstream.Features.Zones;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : Turns the parking.brussels <c>on_street</c> answer into individual parking spaces, one per point, each with its
///              reservation type (0 for an ordinary space).
/// </summary>
public static class ReservedSpaceParser
{
	#region Constants
	/// <summary>
	/// The name of this data in failure messages.
	/// </summary>
	public const string What = "parking.brussels spaces"; // not-user-text: name of the source data in failure messages, logged and never shown
	#endregion

	#region Public Methods
	/// <summary>
	/// Reads the answer of the spaces request.
	/// </summary>
	/// <param name="json">Response body of the reserved spaces request.</param>
	/// <returns>The spaces, or a <c>ParkingBrussels.BadResponse</c> failure.</returns>
	public static Result<IReadOnlyList<ReservedSpace>> Parse(string json)
	{
		return GeoJson.ReadFeatures<IReadOnlyList<ReservedSpace>>(json, UpstreamService.ParkingBrussels, What, FeatureFilter.WithGeometry, features => features
			.SelectMany(feature =>
			{
				var reservation = (int?)JsonValues.Number(GeoJson.Properties(feature), "typres") ?? 0;
				return GeoJson.ReadPoints(feature).Select(point => new ReservedSpace(WebMercator.ToGeo(point), reservation));
			})
			.ToList());
	}
	#endregion
}
