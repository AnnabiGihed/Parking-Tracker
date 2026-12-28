using ParkingTracker.Domain.Features.Accounts.Aggregates;

namespace ParkingTracker.Backend.Application.Features.CarSharing.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Says which account's parked car a request works on and how its revisions are shown (ADR-0058).
/// </summary>
/// <param name="CarAccountId">The account that holds the parking session: the owner's for a member, otherwise the caller's.</param>
/// <param name="RevisionBase">The number added to the revisions a member sees; 0 for every other caller.</param>
/// <param name="IsMember">Whether the caller is the second person of another account's car.</param>
/// <param name="IsShared">Whether two accounts use the car.</param>
public sealed record CarAccess(UserAccountId CarAccountId, long RevisionBase, bool IsMember, bool IsShared)
{
	#region Public Methods
	/// <summary>
	/// Gives the revision the caller sees of a stored revision.
	/// </summary>
	/// <param name="rowRevision">The stored revision.</param>
	/// <returns>The revision for the answer.</returns>
	public long ToSeenRevision(long rowRevision) => rowRevision + RevisionBase;

	/// <summary>
	/// Gives the stored revision the caller means. A revision of the caller's own car, seen while being a member, gives a number
	/// below 1, which no stored revision equals.
	/// </summary>
	/// <param name="seenRevision">The revision the caller sent.</param>
	/// <returns>The stored revision.</returns>
	public long ToRowRevision(long seenRevision) => seenRevision - RevisionBase;
	#endregion
}
