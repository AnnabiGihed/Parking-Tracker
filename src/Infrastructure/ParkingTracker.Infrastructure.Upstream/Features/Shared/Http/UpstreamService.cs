namespace ParkingTracker.Infrastructure.Upstream.Features.Shared.Http;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : The live services the app reads, used to name the failure codes of a source.
/// </summary>
public enum UpstreamService
{
	/// <summary>
	/// The parking.brussels WFS service.
	/// </summary>
	ParkingBrussels,

	/// <summary>
	/// The UrbIS address points.
	/// </summary>
	Urbis,

	/// <summary>
	/// The Brussels Mobility parking rules API.
	/// </summary>
	ParkingRules,

	/// <summary>
	/// The Brussels Mobility roadworks and events layers.
	/// </summary>
	Mobility,

	/// <summary>
	/// The City of Brussels website.
	/// </summary>
	City,

	/// <summary>
	/// The OpenStreetMap Nominatim address search.
	/// </summary>
	Nominatim,

	/// <summary>
	/// The komoot Photon address suggestions, asked while the user types.
	/// </summary>
	Photon,

	/// <summary>
	/// The Open EV Data file of electric vehicle specifications.
	/// </summary>
	OpenEvData,

	/// <summary>
	/// The open data of the RDW, the vehicle register of the Netherlands, which lists the car models.
	/// </summary>
	Rdw,
}
