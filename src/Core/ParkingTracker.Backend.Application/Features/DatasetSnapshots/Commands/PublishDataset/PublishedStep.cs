using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Refresh;
using ParkingTracker.Domain.Features.RefreshRuns.ValueObjects;

namespace ParkingTracker.Backend.Application.Features.DatasetSnapshots.Commands.PublishDataset;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : What happened to one source of a run: the outcome of its step, the failure code of a failed or rejected one, and the
///              rows it moved.
/// </summary>
/// <param name="Outcome">The outcome of the step.</param>
/// <param name="FailureCode">Why the step failed or was rejected, or <see langword="null"/>.</param>
/// <param name="Rows">The number of rows downloaded.</param>
public sealed record PublishedStep(StepOutcome Outcome, FailureCode? FailureCode, int Rows);
