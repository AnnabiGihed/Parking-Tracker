namespace ParkingTracker.RefreshJobs.Tests.Features.Refresh;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Builds the small GeoJSON answers the recorded upstream replays: the same shapes the live services answer with, cut to
///              two or three features, with no personal data. A page that holds as many features as the page size of the tests (two)
///              makes the download ask for the next page, which is how the tests drive the paging.
/// </summary>
internal static class UpstreamFixtures
{
	#region Constants
	/// <summary>
	/// A point in Web Mercator inside Brussels.
	/// </summary>
	private const string Point = "{\"type\":\"Point\",\"coordinates\":[485000,6590000]}";

	/// <summary>
	/// A small square polygon in Web Mercator inside Brussels.
	/// </summary>
	private const string Square = "{\"type\":\"Polygon\",\"coordinates\":[[[485000,6590000],[485100,6590000],[485100,6590100],[485000,6590100],[485000,6590000]]]}";
	#endregion

	#region Public Methods
	/// <summary>
	/// Builds a feature collection.
	/// </summary>
	/// <param name="features">The features.</param>
	/// <returns>The JSON text.</returns>
	public static string Collection(params string[] features) => "{\"type\":\"FeatureCollection\",\"features\":[" + string.Join(",", features) + "]}";

	/// <summary>
	/// Builds a parking rule; the rules API answers features without geometry.
	/// </summary>
	/// <param name="code">The zone code.</param>
	/// <param name="extra">Extra JSON properties.</param>
	/// <returns>The feature.</returns>
	public static string Rule(string code, string extra = "") => $"{{\"geometry\":null,\"properties\":{{\"code\":\"{code}\",\"type\":\"DEROGATION\",\"mo\":1,\"tu\":1,\"sa\":1,\"so\":0,\"special_day\":0{extra}}}}}";

	/// <summary>
	/// Builds a roadworks site.
	/// </summary>
	/// <param name="title">What the site is.</param>
	/// <returns>The feature.</returns>
	public static string Site(string title) => Feature($"\"nature_fr\":\"{title}\",\"road_impl_fr\":\"Rue {title}\",\"str_start_date\":\"01/10/2026\",\"str_end_date\":\"18/12/2027\"");

	/// <summary>
	/// Builds a traffic event.
	/// </summary>
	/// <param name="title">What the event is.</param>
	/// <param name="active">Whether the event is switched on.</param>
	/// <returns>The feature.</returns>
	public static string Event(string title, bool active = true) => Feature($"\"title_fr\":\"{title}\",\"start_time\":\"2026-12-01T08:00:00Z\",\"end_time\":\"2027-12-01T08:00:00Z\",\"is_active\":{(active ? "true" : "false")}");

	/// <summary>
	/// Builds a car park.
	/// </summary>
	/// <param name="name">The name.</param>
	/// <returns>The feature.</returns>
	public static string CarPark(string name) => Feature($"\"name_fr\":\"{name}\",\"operator_fr\":\"Operator\"");

	/// <summary>
	/// Builds a charging point.
	/// </summary>
	/// <param name="operatorName">The operator.</param>
	/// <returns>The feature.</returns>
	public static string Charger(string operatorName) => Feature($"\"operator_name\":\"{operatorName}\",\"charging_points\":\"4\",\"power\":\"22 kW\"");

	/// <summary>
	/// Builds a maille: a small square polygon with the zone code and the French name.
	/// </summary>
	/// <param name="zoneCode">The zone code.</param>
	/// <returns>The feature.</returns>
	public static string Maille(string zoneCode) =>
		$"{{\"geometry\":{Square},\"properties\":{{\"zonecode\":\"{zoneCode}\",\"namefre\":\"Maille {zoneCode}\"}}}}";

	/// <summary>
	/// Builds a street surface of the zone layer of the City of Brussels: a small square polygon of a street where one can park.
	/// </summary>
	/// <param name="id">The identifier of the surface.</param>
	/// <returns>The feature.</returns>
	public static string Zone(string id) =>
		$"{{\"geometry\":{Square},\"properties\":{{\"id\":\"{id}\",\"pn_name_fr\":\"Rue {id}\",\"pn_name_du\":\"Straat {id}\",\"mu_name_fr\":\"BRUXELLES\",\"typreg\":1,\"ZoneId1\":\"Z{id}\"}}}}";

	/// <summary>
	/// Builds a reserved space of the City of Brussels: a point with a reservation type.
	/// </summary>
	/// <returns>The feature.</returns>
	public static string Space() => Feature("\"typres\":2");

	/// <summary>
	/// Builds an address point of the City of Brussels.
	/// </summary>
	/// <param name="number">The house number.</param>
	/// <returns>The feature.</returns>
	public static string Address(string number) => Feature($"\"adrn\":\"{number}\"");

	/// <summary>
	/// Builds the outline of a municipality: a small square multi-polygon with the properties of the UrbIS layer.
	/// </summary>
	/// <param name="nationalCode">The national code.</param>
	/// <param name="name">The name of the municipality.</param>
	/// <returns>The feature.</returns>
	public static string Outline(string nationalCode, string name) =>
		"{\"geometry\":{\"type\":\"MultiPolygon\",\"coordinates\":[[[[485000,6590000],[485100,6590000],[485100,6590100],[485000,6590100],[485000,6590000]]]]},"
		+ $"\"properties\":{{\"national_code\":\"{nationalCode}\",\"name_fr\":\"{name}\",\"name_nl\":\"{name}\"}}}}";

	/// <summary>
	/// Builds the outlines of the 19 municipalities (national codes 21001 to 21019), named after their code, leaving out the
	/// codes given.
	/// </summary>
	/// <param name="leftOut">The national codes to leave out.</param>
	/// <returns>The features.</returns>
	public static string[] Outlines(params string[] leftOut) =>
		[.. Enumerable.Range(21001, 19).Select(code => code.ToString(System.Globalization.CultureInfo.InvariantCulture)).Where(code => !leftOut.Contains(code)).Select(code => Outline(code, "M" + code))];
	#endregion

	#region Private Helpers
	/// <summary>
	/// Builds a point feature with properties.
	/// </summary>
	/// <param name="properties">The JSON properties.</param>
	/// <returns>The feature.</returns>
	private static string Feature(string properties) => $"{{\"geometry\":{Point},\"properties\":{{{properties}}}}}";
	#endregion
}
