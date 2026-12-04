using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Features.Administration.Errors;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The errors of the admin use cases that no aggregate gives: a snapshot that does not exist. Codes are stable and
///              dotted. The missing area and the missing run are <c>PublicationErrors.AreaNotFound</c> and
///              <c>PublicationErrors.RunNotFound</c>.
/// </summary>
public static class AdministrationErrors
{
	#region Static Instances
	/// <summary>
	/// The dataset snapshot does not exist, or was discarded or cleaned up already.
	/// </summary>
	public static readonly Error SnapshotNotFound = new("DatasetSnapshot.NotFound", "The dataset snapshot does not exist.");

	/// <summary>
	/// The snapshot is older than the dataset published for the same area and source, so approving it would publish older data over newer data.
	/// </summary>
	public static readonly Error SnapshotOlderThanPublished = new("DatasetSnapshot.OlderThanPublished", "The snapshot was fetched before the dataset that is published now, so it cannot replace it. Discard it.");
	#endregion
}
