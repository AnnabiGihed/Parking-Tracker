using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Refresh;
using ParkingTracker.Domain.Features.RefreshRuns.ValueObjects.Runs;

namespace ParkingTracker.Backend.Application.Features.RefreshRuns.Commands.FinishRefreshRun;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : How a refresh run ended: its status, the code that failed it, the code of every failed or rejected step (the job
///              decides on a retry from those), the attempt number and the rows each step moved.
/// </summary>
/// <param name="Status">The final status.</param>
/// <param name="FailureCode">Why the run failed, or <see langword="null"/> when it succeeded.</param>
/// <param name="StepFailures">The code of every failed or rejected step.</param>
/// <param name="Attempt">The attempt number of the run.</param>
/// <param name="Rows">The rows each step moved, by source.</param>
public sealed record FinishedRun(RunStatus Status, FailureCode? FailureCode, IReadOnlyList<FailureCode> StepFailures, int Attempt, IReadOnlyDictionary<SourceKind, int> Rows);
