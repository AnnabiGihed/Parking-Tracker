using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;

namespace ParkingTracker.RefreshJobs.Features.Refresh;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The name of each municipality as the zone layer of parking.brussels writes it (the <c>mu</c> value of the reference data
///              of the municipalities), by area code. The refresh of a municipality filters the zone layer on this name on the server.
/// </summary>
public static class ZoneMunicipalityNames
{
	#region Static Instances
	/// <summary>
	/// The zone-layer name of each municipality, by area code.
	/// </summary>
	private static readonly Dictionary<string, string> NameByAreaCode = new(StringComparer.Ordinal)
	{
		["bruxelles"] = "BRUXELLES",
		["anderlecht"] = "ANDERLECHT",
		["auderghem"] = "AUDERGHEM",
		["berchem"] = "BERCHEM-SAINTE-AGATHE",
		["etterbeek"] = "ETTERBEEK",
		["evere"] = "EVERE",
		["forest"] = "FOREST",
		["ganshoren"] = "GANSHOREN",
		["ixelles"] = "IXELLES",
		["jette"] = "JETTE",
		["koekelberg"] = "KOEKELBERG",
		["molenbeek"] = "MOLENBEEK-SAINT-JEAN",
		["saint-gilles"] = "SAINT-GILLES",
		["saint-josse"] = "SAINT-JOSSE-TEN-NOODE",
		["schaerbeek"] = "SCHAERBEEK",
		["uccle"] = "UCCLE",
		["watermael"] = "WATERMAEL-BOITSFORT",
		["woluwe-lambert"] = "WOLUWE-SAINT-LAMBERT",
		["woluwe-pierre"] = "WOLUWE-SAINT-PIERRE",
	};
	#endregion

	#region Public Methods
	/// <summary>
	/// Finds the zone-layer name of a municipality.
	/// </summary>
	/// <param name="areaCode">The code of the area.</param>
	/// <returns>The name, or <see langword="null"/> for the region and for a code that is not one of the 19 municipalities.</returns>
	public static string? Find(AreaCode areaCode)
	{
		ArgumentNullException.ThrowIfNull(areaCode);
		return NameByAreaCode.GetValueOrDefault(areaCode.Value);
	}
	#endregion
}
