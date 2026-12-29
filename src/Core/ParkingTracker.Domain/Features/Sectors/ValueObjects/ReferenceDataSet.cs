using ParkingTracker.Domain.Features.LowEmissionZones.ValueObjects;
using ParkingTracker.Domain.Features.Sectors.ValueObjects.Municipalities;
using ParkingTracker.Domain.Features.Sectors.ValueObjects.SectorParts;
using ParkingTracker.Domain.Features.VehicleCatalogue.ValueObjects;

namespace ParkingTracker.Domain.Features.Sectors.ValueObjects;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : All reference data the server publishes: the municipalities, the City of Brussels sectors, the
///              sectors that carry tolerance agreements, the curated vehicle makes and the rules of the low-emission zone.
/// </summary>
/// <param name="Municipalities">The 19 municipalities of the Brussels-Capital Region.</param>
/// <param name="CitySectors">The City of Brussels residents' sectors, read from the official PDFs.</param>
/// <param name="ToleranceSectors">Sectors that carry tolerance agreements with neighbouring municipalities.</param>
/// <param name="VehicleMakes">The curated vehicle makes in the order the screens show them; the phone receives no aliases, so its entries carry none.</param>
/// <param name="LowEmissionZone">The rules of the Brussels low-emission zone, or <see langword="null"/> while they are not published.</param>
public sealed record ReferenceDataSet(
	IReadOnlyList<Municipality> Municipalities,
	IReadOnlyList<SectorDefinition> CitySectors,
	IReadOnlyList<SectorDefinition> ToleranceSectors,
	IReadOnlyList<VehicleMakeEntry> VehicleMakes,
	LowEmissionRules? LowEmissionZone = null);
