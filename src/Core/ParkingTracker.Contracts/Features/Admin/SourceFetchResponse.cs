namespace ParkingTracker.Contracts.Features.Admin;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The step of one source in a refresh run.
/// </summary>
/// <param name="Source">The source.</param>
/// <param name="Outcome">Published, Unchanged, Rejected or Failed.</param>
/// <param name="Requests">The number of upstream requests.</param>
/// <param name="Rows">The number of rows.</param>
/// <param name="Bytes">The number of bytes downloaded.</param>
/// <param name="DurationMs">How long the step took, in milliseconds.</param>
/// <param name="FailureCode">Why the step failed or was refused, or <see langword="null"/>.</param>
/// <param name="FailureMessage">The message of the failure, free of private data, or <see langword="null"/>.</param>
/// <param name="SnapshotId">The snapshot the step wrote or verified, or <see langword="null"/>.</param>
public sealed record SourceFetchResponse(string Source, string Outcome, int Requests, int Rows, long Bytes, int DurationMs, string? FailureCode, string? FailureMessage, Guid? SnapshotId);
