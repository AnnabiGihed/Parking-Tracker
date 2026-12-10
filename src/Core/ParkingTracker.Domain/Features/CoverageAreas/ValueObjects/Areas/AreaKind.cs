using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;

namespace ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : What a coverage area covers, which decides the sources and refresh jobs it has. The numbers are stable.
/// </summary>
public enum AreaKind
{
	/// <summary>
	/// One municipality: its zones, spaces, mailles and address points, and for Bruxelles the City documents.
	/// </summary>
	Municipality = 1,

	/// <summary>
	/// The whole region: the rules, roadworks, car parks and charging points.
	/// </summary>
	Region = 2,
}
