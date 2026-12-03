namespace ParkingTracker.Backend.Application.Features.DatasetSnapshots.Models;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : How much the cleanup deleted.
/// </summary>
/// <param name="Superseded">The superseded snapshots deleted.</param>
/// <param name="Rejected">The rejected snapshots deleted.</param>
/// <param name="Staged">The staged or validated snapshots deleted.</param>
/// <param name="Runs">The runs deleted.</param>
public sealed record CleanupCounts(int Superseded, int Rejected, int Staged, int Runs);
