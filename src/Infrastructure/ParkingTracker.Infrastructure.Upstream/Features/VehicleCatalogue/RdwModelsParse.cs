using ParkingTracker.Domain.Features.VehicleCatalogue.ValueObjects;

namespace ParkingTracker.Infrastructure.Upstream.Features.VehicleCatalogue;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : What reading the RDW answer gave (ADR-0048): the models of the curated makes, and how many rows were left out and
///              why, so that the run log can report them instead of the run failing on one odd row. The names of the makes that were
///              dropped tell a person which make is worth adding to the curated makes.
/// </summary>
/// <param name="Rows">The models, ordered by make code, then the most registered first, then by name.</param>
/// <param name="RowsRead">The number of rows of the answer.</param>
/// <param name="MalformedRows">The number of rows skipped because the make, the model or the count was missing or unusable.</param>
/// <param name="UnresolvedRows">The number of rows dropped because the make is not one of the curated makes.</param>
/// <param name="TopUnresolvedMakes">The makes behind <paramref name="UnresolvedRows"/> with the most registrations, as <c>NAME=registrations</c>, the largest first; at most ten.</param>
public sealed record RdwModelsParse(
	IReadOnlyList<VehicleModelEntry> Rows,
	int RowsRead,
	int MalformedRows,
	int UnresolvedRows,
	IReadOnlyList<string> TopUnresolvedMakes);
