using ParkingTracker.Domain.Features.VehicleCatalogue.ValueObjects;

namespace ParkingTracker.Infrastructure.Upstream.Features.VehicleCatalogue;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : What reading the Open EV Data file gave: the cars, and how many entries were left out, so that a run can report
///              them instead of failing on one bad entry.
/// </summary>
/// <param name="Rows">The cars, in file order.</param>
/// <param name="MalformedEntries">The number of entries skipped because a required value was missing or of the wrong kind.</param>
/// <param name="NonCarEntries">The number of well-formed entries left out because they are motorbikes, microcars or another type.</param>
/// <param name="DuplicateEntries">The number of car entries left out because an earlier entry has the same identifier; the first is kept.</param>
public sealed record OpenEvDataParse(IReadOnlyList<EvSpecification> Rows, int MalformedEntries, int NonCarEntries, int DuplicateEntries);
