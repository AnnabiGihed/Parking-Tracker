namespace ParkingTracker.Contracts.Features.Admin;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The dataset snapshots the admin asked for, newest first.
/// </summary>
/// <param name="Snapshots">The snapshots, at most 200.</param>
public sealed record DatasetSnapshotsResponse(IReadOnlyList<DatasetSnapshotResponse> Snapshots);
