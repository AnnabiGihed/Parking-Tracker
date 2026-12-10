using System.Globalization;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;

namespace ParkingTracker.Infrastructure.Upstream.Features.Shared.Http;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : Builds the request addresses of the live sources, with the parameters the first version of the app sent: WFS 2.0.0
///              GeoJSON in EPSG:3857 with an EPSG:4326 bounding box, no cache.
/// </summary>
public static class SourceRequests
{
	#region Constants
	/// <summary>
	/// The parking.brussels WFS service.
	/// </summary>
	public const string ParkingBrusselsWfs = "https://ows.parking.brussels/ws/ParkingBrussels/ows";

	/// <summary>
	/// The UrbIS WFS service of Brussels Mobility.
	/// </summary>
	public const string UrbisWfs = "https://data.mobility.brussels/geoserver/bm_urbis/wfs";

	/// <summary>
	/// The Brussels Mobility WFS service (roadworks, events, car parks, charging points).
	/// </summary>
	public const string MobilityWfs = "https://data.mobility.brussels/geoserver/ows";

	/// <summary>
	/// The Brussels Mobility parking rules API.
	/// </summary>
	public const string RulesApi = "https://api.mobility.brussels/datasets/v1/parking/collections/regulations_rules/items/";

	/// <summary>
	/// The query every WFS request starts with.
	/// </summary>
	internal const string WfsPrefix = "service=WFS&version=2.0.0&request=GetFeature&outputFormat=application/json";

	/// <summary>
	/// The largest page the services return.
	/// </summary>
	private const int MaxPageSize = 5000;

	/// <summary>
	/// The largest page the rules API returns.
	/// </summary>
	private const int MaxRulesPageSize = 500;
	#endregion

	#region Public Methods
	/// <summary>
	/// Builds the request for the street surfaces of the regulation zones in a box.
	/// </summary>
	/// <param name="box">Bounding box of the area to request.</param>
	/// <returns>Request address of the zones layer for the box.</returns>
	public static string Zones(GeoBox box)
	{
		return $"{ParkingBrusselsWfs}?{WfsPrefix}&typeNames=ParkingBrussels:regulation_zones&srsName=EPSG:3857&count=3000&bbox={BoundingBox(box)}";
	}

	/// <summary>
	/// Builds the request for the individual on-street parking spaces in a box.
	/// </summary>
	/// <param name="box">Bounding box of the area to request.</param>
	/// <returns>Request address of the reserved spaces layer for the box.</returns>
	public static string Spaces(GeoBox box) => Layer(ParkingBrusselsWfs, "ParkingBrussels:on_street", box);

	/// <summary>
	/// Builds the request for the sector areas (mailles) in a box.
	/// </summary>
	/// <param name="box">Bounding box of the area to request.</param>
	/// <returns>Request address of the sector mailles layer for the box.</returns>
	public static string Mailles(GeoBox box) => Layer(ParkingBrusselsWfs, "ParkingBrussels:permit_secteurs_mailles", box);

	/// <summary>
	/// Builds the request for the official address points in a box.
	/// </summary>
	/// <param name="box">Bounding box of the area to request.</param>
	/// <returns>Request address of the address points for the box.</returns>
	public static string AddressPoints(GeoBox box)
	{
		return $"{UrbisWfs}?{WfsPrefix}&typeNames=bm_urbis:urbadm_adpt&srsName=EPSG:3857&propertyName=adrn,geom&count=5000&bbox={BoundingBox(box)}";
	}

	/// <summary>
	/// Builds the request for the roadworks sites in a box.
	/// </summary>
	/// <param name="box">Bounding box of the area to request.</param>
	/// <returns>Request address of the roadworks layer for the box.</returns>
	public static string Roadworks(GeoBox box) => Layer(MobilityWfs, "bm_osiris:chantiers_actu", box);

	/// <summary>
	/// Builds the request for the traffic events in a box.
	/// </summary>
	/// <param name="box">Bounding box of the area to request.</param>
	/// <returns>Request address of the traffic events layer for the box.</returns>
	public static string TrafficEvents(GeoBox box) => Layer(MobilityWfs, "bm_traffic:events", box);

	/// <summary>
	/// Builds the request for the public car parks in a box.
	/// </summary>
	/// <param name="box">Bounding box of the area to request.</param>
	/// <returns>Request address of the car parks layer for the box.</returns>
	public static string CarParks(GeoBox box) => Layer(MobilityWfs, "bm_parking:parkingpublic", box);

	/// <summary>
	/// Builds the request for the charging points in a box.
	/// </summary>
	/// <param name="box">Bounding box of the area to request.</param>
	/// <returns>Request address of the charging points layer for the box.</returns>
	public static string Chargers(GeoBox box) => Layer(MobilityWfs, "bm_equipment:evse", box);

	/// <summary>
	/// Builds the request for the list of every sector area (code and names, no shapes), for the card form.
	/// </summary>
	/// <returns>Request address of the sector list.</returns>
	public static string MailleList()
	{
		return $"{ParkingBrusselsWfs}?{WfsPrefix}&typeNames=ParkingBrussels:permit_secteurs_mailles&propertyName=zonecode,namefre,namedut";
	}

	/// <summary>
	/// Builds the request for the parking rules.
	/// </summary>
	/// <param name="code">The zone code, or <see langword="null"/> for the rules of every zone.</param>
	/// <returns>Request address of the parking rules, optionally for one zone code.</returns>
	public static string Rules(string? code)
	{
		return $"{RulesApi}?f=json&limit=500{(string.IsNullOrEmpty(code) ? string.Empty : "&code=" + Uri.EscapeDataString(code))}";
	}
	#endregion

	#region Paged Requests
	/// <summary>
	/// Builds one page of a layer for a tile, sorted by the layer's key so that paging is stable.
	/// </summary>
	/// <param name="layer">The layer to request.</param>
	/// <param name="tile">Bounding box of the tile to request.</param>
	/// <param name="startIndex">Zero-based index of the first feature of the page.</param>
	/// <param name="pageSize">Number of features of the page, from 1 to 5000.</param>
	/// <returns>Request address of the page.</returns>
	/// <exception cref="ArgumentOutOfRangeException">The start index is negative or the page size is outside 1 to 5000.</exception>
	public static string Page(WfsLayer layer, GeoBox tile, int startIndex, int pageSize)
	{
		ArgumentNullException.ThrowIfNull(layer);
		ArgumentOutOfRangeException.ThrowIfNegative(startIndex);
		ArgumentOutOfRangeException.ThrowIfLessThan(pageSize, 1);
		ArgumentOutOfRangeException.ThrowIfGreaterThan(pageSize, MaxPageSize);

		var properties = layer.PropertyNames is null ? string.Empty : $"&propertyName={layer.PropertyNames}";
		return $"{layer.BaseAddress}?{WfsPrefix}&typeNames={layer.TypeName}&srsName=EPSG:3857{properties}&sortBy={layer.SortKey}+ASC&startIndex={startIndex}&count={pageSize}&bbox={BoundingBox(tile)}";
	}

	/// <summary>
	/// Builds one page of a layer filtered on the server with a CQL filter instead of a box, sorted by the layer's key so that
	/// paging is stable. It is for the layers whose features carry the municipality they belong to.
	/// </summary>
	/// <param name="layer">The layer to request.</param>
	/// <param name="cqlFilter">The CQL filter, for example <c>mu_id=7400</c>; it is URL-encoded here.</param>
	/// <param name="startIndex">Zero-based index of the first feature of the page.</param>
	/// <param name="pageSize">Number of features of the page, from 1 to 5000.</param>
	/// <returns>Request address of the page.</returns>
	/// <exception cref="ArgumentException">The filter is empty.</exception>
	/// <exception cref="ArgumentOutOfRangeException">The start index is negative or the page size is outside 1 to 5000.</exception>
	public static string FilteredPage(WfsLayer layer, string cqlFilter, int startIndex, int pageSize)
	{
		ArgumentNullException.ThrowIfNull(layer);
		ArgumentException.ThrowIfNullOrWhiteSpace(cqlFilter);
		ArgumentOutOfRangeException.ThrowIfNegative(startIndex);
		ArgumentOutOfRangeException.ThrowIfLessThan(pageSize, 1);
		ArgumentOutOfRangeException.ThrowIfGreaterThan(pageSize, MaxPageSize);

		var properties = layer.PropertyNames is null ? string.Empty : $"&propertyName={layer.PropertyNames}";
		return $"{layer.BaseAddress}?{WfsPrefix}&typeNames={layer.TypeName}&srsName=EPSG:3857{properties}&sortBy={layer.SortKey}+ASC&startIndex={startIndex}&count={pageSize}&cql_filter={Uri.EscapeDataString(cqlFilter)}";
	}

	/// <summary>
	/// Builds one page of the parking rules API, which pages with an offset.
	/// </summary>
	/// <param name="offset">Zero-based index of the first rule of the page.</param>
	/// <param name="limit">Number of rules of the page, from 1 to 500.</param>
	/// <returns>Request address of the page.</returns>
	/// <exception cref="ArgumentOutOfRangeException">The offset is negative or the limit is outside 1 to 500.</exception>
	public static string RulesPage(int offset, int limit)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(offset);
		ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);
		ArgumentOutOfRangeException.ThrowIfGreaterThan(limit, MaxRulesPageSize);
		return $"{RulesApi}?f=json&limit={limit}&offset={offset}";
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Builds the address of one layer of a WFS service for a box.
	/// </summary>
	/// <param name="baseAddress">Base address of the WFS service.</param>
	/// <param name="layer">Name of the WFS layer.</param>
	/// <param name="box">Bounding box of the area to request.</param>
	/// <returns>Request address of the layer for the box.</returns>
	private static string Layer(string baseAddress, string layer, GeoBox box)
	{
		return $"{baseAddress}?{WfsPrefix}&typeNames={layer}&srsName=EPSG:3857&count=5000&bbox={BoundingBox(box)}";
	}

	/// <summary>
	/// Formats a bounding box as the WFS service expects it.
	/// </summary>
	/// <param name="box">Bounding box of the area to request.</param>
	/// <returns>The bounding box text.</returns>
	internal static string BoundingBox(GeoBox box)
	{
		var culture = CultureInfo.InvariantCulture;
		return $"{box.South.ToString("F6", culture)},{box.West.ToString("F6", culture)},{box.North.ToString("F6", culture)},{box.East.ToString("F6", culture)},urn:ogc:def:crs:EPSG::4326";
	}
	#endregion
}
