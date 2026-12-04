namespace ParkingTracker.Infrastructure.Upstream.Features.Shared.Http;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Describes a WFS layer the server reads page by page: where it lives, its name, the key that keeps paging stable and
///              the properties to ask for.
/// </summary>
/// <param name="BaseAddress">Address of the WFS service.</param>
/// <param name="TypeName">Qualified name of the layer.</param>
/// <param name="SortKey">Unique attribute the pages are sorted by.</param>
/// <param name="PropertyNames">Comma-separated properties to request, or <see langword="null"/> for all of them.</param>
public sealed record WfsLayer(string BaseAddress, string TypeName, string SortKey, string? PropertyNames = null)
{
	#region Public Fields
	/// <summary>
	/// The regulation zones.
	/// </summary>
	public static readonly WfsLayer Zones = new(SourceRequests.ParkingBrusselsWfs, "ParkingBrussels:regulation_zones", "id");

	/// <summary>
	/// The individual on-street parking spaces.
	/// </summary>
	public static readonly WfsLayer Spaces = new(SourceRequests.ParkingBrusselsWfs, "ParkingBrussels:on_street", "id");

	/// <summary>
	/// The sector areas (mailles).
	/// </summary>
	public static readonly WfsLayer Mailles = new(SourceRequests.ParkingBrusselsWfs, "ParkingBrussels:permit_secteurs_mailles", "id");

	/// <summary>
	/// The official address points, with the municipality the server assigns them to.
	/// </summary>
	public static readonly WfsLayer AddressPoints = new(SourceRequests.UrbisWfs, "bm_urbis:urbadm_adpt", "ogc_fid", "adrn,geom,ogc_fid,mu_id");

	/// <summary>
	/// The outlines of the 19 municipalities of the region, which tell what areas a bounding box touches.
	/// </summary>
	public static readonly WfsLayer AreaOutlines = new(SourceRequests.UrbisWfs, "bm_urbis:urbadm_mu", "national_code", "national_code,name_fr,name_nl,geom");

	/// <summary>
	/// The roadworks sites.
	/// </summary>
	public static readonly WfsLayer Roadworks = new(SourceRequests.MobilityWfs, "bm_osiris:chantiers_actu", "objectid");

	/// <summary>
	/// The traffic events.
	/// </summary>
	public static readonly WfsLayer TrafficEvents = new(SourceRequests.MobilityWfs, "bm_traffic:events", "fid");

	/// <summary>
	/// The public car parks.
	/// </summary>
	public static readonly WfsLayer CarParks = new(SourceRequests.MobilityWfs, "bm_parking:parkingpublic", "gid");

	/// <summary>
	/// The charging points.
	/// </summary>
	public static readonly WfsLayer Chargers = new(SourceRequests.MobilityWfs, "bm_equipment:evse", "gid");
	#endregion
}
