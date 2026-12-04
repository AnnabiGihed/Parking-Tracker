using ParkingTracker.Domain.Features.DatasetSnapshots.ValueObjects;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Domain.Features.DatasetSnapshots.Errors;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The errors of the dataset snapshot; each code is stable and dotted.
/// </summary>
public static class DatasetSnapshotErrors
{
	#region Public Methods
	/// <summary>
	/// Creates the error of a change of status the life of a snapshot does not allow.
	/// </summary>
	/// <param name="from">The current status.</param>
	/// <param name="to">The status asked for.</param>
	/// <returns>The error.</returns>
	public static Error TransitionNotAllowed(SnapshotStatus from, SnapshotStatus to)
	{
		return new Error("DatasetSnapshot.Status.TransitionNotAllowed", $"A {from} snapshot cannot become {to}.");
	}

	/// <summary>
	/// Creates the error of a discard that the status of the snapshot does not allow: only a rejected snapshot is discarded.
	/// </summary>
	/// <param name="status">The current status.</param>
	/// <returns>The error.</returns>
	public static Error DiscardNotAllowed(SnapshotStatus status)
	{
		return new Error("DatasetSnapshot.Discard.NotAllowed", $"A {status} snapshot cannot be discarded; only a rejected one can.");
	}
	#endregion
}
