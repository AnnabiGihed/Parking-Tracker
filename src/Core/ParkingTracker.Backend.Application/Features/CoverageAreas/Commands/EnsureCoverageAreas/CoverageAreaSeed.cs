using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Refresh;

namespace ParkingTracker.Backend.Application.Features.CoverageAreas.Commands.EnsureCoverageAreas;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The default of one coverage area: its code, what it covers and the schedule each of its jobs starts with. A seed is
///              only a starting point: an area that exists keeps the schedules it has.
/// </summary>
/// <param name="Code">The code of the area.</param>
/// <param name="Kind">What the area covers.</param>
/// <param name="Schedules">The schedule each job of the area starts with.</param>
public sealed record CoverageAreaSeed(string Code, AreaKind Kind, IReadOnlyDictionary<RefreshJob, RefreshSchedule> Schedules);
