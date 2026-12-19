using ParkingTracker.Domain.Features.Availability.ValueObjects;

namespace ParkingTracker.Backend.Application.Features.Availability.Abstractions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Gives each driver one voice (ADR-0045 section 3): it accepts at most one <see cref="ContributionKind.Parked"/> and one
///              <see cref="ContributionKind.Left"/> per account and segment in 30 minutes, so the <c>Left</c> count of a window is a count of
///              distinct accounts. It lives in the memory of the process only and is forgotten at a restart.
/// </summary>
public interface IContributionLedger
{
	#region Methods
	/// <summary>
	/// Records a contribution when the account has not made the same one in the last 30 minutes.
	/// </summary>
	/// <param name="accountId">The account; it is kept only as a keyed hash.</param>
	/// <param name="segmentKey">The key of the segment.</param>
	/// <param name="kind">The kind of the contribution.</param>
	/// <param name="now">The moment of the contribution; the caller reads its clock once and uses the same value for the bucket, so the window and the bucket never disagree. An entry is forgotten 30 minutes after it.</param>
	/// <returns><see langword="true"/> when the contribution is new and was recorded; <see langword="false"/> for a repeat, or when the ledger is full.</returns>
	bool TryRecord(Guid accountId, string segmentKey, ContributionKind kind, DateTimeOffset now);
	#endregion
}
