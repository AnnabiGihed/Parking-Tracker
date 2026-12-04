namespace ParkingTracker.Contracts.Features.Admin;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : One open problem of the data pipeline.
/// </summary>
/// <param name="Kind">SourceNotFresh, RunFailed or SnapshotRejected.</param>
/// <param name="AreaCode">The code of the area it concerns.</param>
/// <param name="Source">The source it concerns, or <see langword="null"/>.</param>
/// <param name="Job">The refresh job it concerns, or <see langword="null"/>.</param>
/// <param name="Reference">The identifier of the run or the snapshot it concerns, or <see langword="null"/>.</param>
/// <param name="Detail">What is wrong, free of private data.</param>
/// <param name="Since">Since when it has been wrong, or <see langword="null"/> for a source never published.</param>
public sealed record AdminAlertResponse(string Kind, string AreaCode, string? Source, string? Job, Guid? Reference, string Detail, DateTimeOffset? Since);
