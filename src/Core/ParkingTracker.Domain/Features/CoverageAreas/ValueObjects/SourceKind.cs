using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;

namespace ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The upstream datasets the server keeps a published snapshot of, one per coverage area and kind. The numbers are
///              stable: a kind is never renumbered or removed, because runs, snapshots and published datasets record it.
/// </summary>
public enum SourceKind
{
	/// <summary>
	/// The street surfaces with their zone colour and municipality.
	/// </summary>
	Zones = 1,

	/// <summary>
	/// The reserved on-street spaces.
	/// </summary>
	Spaces = 2,

	/// <summary>
	/// The mailles of the resident cards and the options of the card form.
	/// </summary>
	Mailles = 3,

	/// <summary>
	/// The address points.
	/// </summary>
	AddressPoints = 4,

	/// <summary>
	/// The paid days, hours and tariffs of the region.
	/// </summary>
	Rules = 5,

	/// <summary>
	/// The roadworks and traffic events of the region.
	/// </summary>
	Works = 6,

	/// <summary>
	/// The car parks of the region, a map layer only.
	/// </summary>
	CarParks = 7,

	/// <summary>
	/// The electric charging points of the region, a map layer only.
	/// </summary>
	Chargers = 8,

	/// <summary>
	/// The fingerprints of the City of Brussels sector documents.
	/// </summary>
	CityDocuments = 9,

	/// <summary>
	/// The outlines of the municipalities, which tell what areas a bounding box touches.
	/// </summary>
	AreaOutlines = 10,

	/// <summary>
	/// The municipalities of the region and how the resident card works in each (reference data, ADR-0043).
	/// </summary>
	Municipalities = 11,

	/// <summary>
	/// The sectors of the City of Brussels with their streets and the fingerprints of their documents (reference data, ADR-0043).
	/// </summary>
	CitySectors = 12,

	/// <summary>
	/// The sectors that carry tolerance agreements with neighbouring municipalities (reference data, ADR-0043).
	/// </summary>
	ToleranceSectors = 13,

	/// <summary>
	/// The curated vehicle makes: the stable codes the vehicles of the accounts store, the display names and the spellings that the
	/// vehicle catalogue sources use (reference data, ADR-0042, ADR-0043).
	/// </summary>
	VehicleMakes = 14,

	/// <summary>
	/// The car models of every curated make with their first and last year of registration, built monthly from the RDW register of
	/// the Netherlands (ADR-0048).
	/// </summary>
	VehicleModels = 15,

	/// <summary>
	/// The rules of the Brussels low-emission zone for passenger cars, read from lez.brussels (reference data, ADR-0043).
	/// </summary>
	LowEmissionZoneRules = 16,
}
