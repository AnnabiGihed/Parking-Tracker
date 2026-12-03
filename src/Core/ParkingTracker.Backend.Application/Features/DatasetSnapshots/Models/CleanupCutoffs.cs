namespace ParkingTracker.Backend.Application.Features.DatasetSnapshots.Models;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The moments the cleanup keeps each kind of data until: what is older is deleted.
/// </summary>
/// <param name="SupersededReplacedBeforeUtc">A superseded snapshot goes when its replacement was fetched before this moment.</param>
/// <param name="RejectedBeforeUtc">A rejected snapshot goes when it was fetched before this moment.</param>
/// <param name="StagedBeforeUtc">A staged or validated snapshot, left by a run that stopped, goes when it was fetched before this moment.</param>
/// <param name="RunsStartedBeforeUtc">A finished run goes when it started before this moment.</param>
public sealed record CleanupCutoffs(DateTime SupersededReplacedBeforeUtc, DateTime RejectedBeforeUtc, DateTime StagedBeforeUtc, DateTime RunsStartedBeforeUtc);
