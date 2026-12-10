using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;

namespace ParkingTracker.Backend.Application.Features.RefreshRuns.Commands.StartRefreshRun;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The answer of <see cref="StartRefreshRunCommand"/>: the run that started, its attempt number and the sources it must
///              publish or verify.
/// </summary>
/// <param name="RunId">The identifier of the run.</param>
/// <param name="Attempt">The attempt number for the scheduled date, from 1.</param>
/// <param name="RequiredSources">The sources the job must publish or verify, in order.</param>
public sealed record StartedRun(Guid RunId, int Attempt, IReadOnlyList<SourceKind> RequiredSources);
