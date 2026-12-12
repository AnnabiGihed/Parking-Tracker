namespace ParkingTracker.Application.Features.AccountResources.Abstractions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : What a write of an account resource answered (ADR-0043): saved, stale, moved or rejected for good.
/// </summary>
public enum ResourceWriteOutcome
{
	/// <summary>
	/// The server stored the change and sent the new revision.
	/// </summary>
	Saved = 0,

	/// <summary>
	/// The revision or the create-only condition did not hold (412): read the resource again.
	/// </summary>
	Stale = 1,

	/// <summary>
	/// The server refused for a reason that a retry does not fix (400, 413, 428).
	/// </summary>
	Rejected = 2,

	/// <summary>
	/// The profile document was split into the resources of the account (409 <c>profile-moved</c>); the write is kept and not saved.
	/// </summary>
	Moved = 3,
}
