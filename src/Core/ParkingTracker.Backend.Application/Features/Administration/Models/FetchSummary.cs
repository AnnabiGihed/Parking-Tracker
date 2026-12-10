using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Refresh;
using ParkingTracker.Domain.Features.RefreshRuns.ValueObjects;

namespace ParkingTracker.Backend.Application.Features.Administration.Models;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The step of one source in a refresh run: how it ended, how much it moved and why it failed.
/// </summary>
/// <param name="Source">The source.</param>
/// <param name="Outcome">How the step ended.</param>
/// <param name="Requests">The number of upstream requests.</param>
/// <param name="Rows">The number of rows.</param>
/// <param name="Bytes">The number of bytes downloaded.</param>
/// <param name="DurationMs">How long the step took, in milliseconds.</param>
/// <param name="FailureCode">Why the step failed or was refused, or <see langword="null"/>.</param>
/// <param name="FailureMessage">The message of the failure, free of private data, or <see langword="null"/>.</param>
/// <param name="SnapshotId">The snapshot the step wrote or verified, or <see langword="null"/> when there is none.</param>
public sealed record FetchSummary(
	SourceKind Source,
	StepOutcome Outcome,
	int Requests,
	int Rows,
	long Bytes,
	int DurationMs,
	string? FailureCode,
	string? FailureMessage,
	Guid? SnapshotId);
