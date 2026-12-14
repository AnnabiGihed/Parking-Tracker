using ParkingTracker.Domain.Features.Zones.ValueObjects.Mailles;
using ParkingTracker.Infrastructure.Upstream.Features.Shared.Http;
using ParkingTracker.Infrastructure.Upstream.Features.Shared.Parsing;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Infrastructure.Upstream.Features.Zones;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : Turns the parking.brussels answer of the sector list (zone code and names only, no shapes) into the areas the
///              card form offers. An entry without a zone code is left out.
/// </summary>
public static class MailleOptionParser
{
	#region Constants
	/// <summary>
	/// Short description of the request, used in error messages.
	/// </summary>
	public const string What = "parking.brussels sector list"; // not-user-text: name of the source data in failure messages, logged and never shown
	#endregion

	#region Public Methods
	/// <summary>
	/// Reads the answer of the sector list request.
	/// </summary>
	/// <param name="json">Response body of the sector list request.</param>
	/// <returns>The areas, or a <c>ParkingBrussels.BadResponse</c> failure.</returns>
	public static Result<IReadOnlyList<MailleOption>> Parse(string json)
	{
		return GeoJson.ReadFeatures<IReadOnlyList<MailleOption>>(json, UpstreamService.ParkingBrussels, What, FeatureFilter.All, features => features
			.Select(feature => new MailleOption(JsonValues.Text(GeoJson.Properties(feature), "zonecode") ?? string.Empty, JsonValues.Text(GeoJson.Properties(feature), "namefre")))
			.Where(option => option.ZoneCode.Length > 0)
			.ToList());
	}
	#endregion
}
