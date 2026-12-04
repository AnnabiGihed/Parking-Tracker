namespace ParkingTracker.Backend.Application.Features.Administration.Models;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The kinds of open problem the admin alerts list. The numbers are stable.
/// </summary>
public enum AlertKind
{
	/// <summary>
	/// A source of an area is not fresh: stale, failing or never published.
	/// </summary>
	SourceNotFresh = 1,

	/// <summary>
	/// A refresh run failed in the last 24 hours and no later run of the same job succeeded.
	/// </summary>
	RunFailed = 2,

	/// <summary>
	/// A snapshot the guard refused waits for an admin to approve or discard it.
	/// </summary>
	SnapshotRejected = 3,
}
