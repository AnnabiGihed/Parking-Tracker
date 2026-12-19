namespace ParkingTracker.Contracts.Features.Admin.AvailabilityTotals;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The region-wide daily totals of spot availability for the admin app (ADR-0045 section 3), newest day first. There is no
///              figure per segment, area or account, because a small count can point to one driver.
/// </summary>
/// <param name="Days">The number of days the report looks back.</param>
/// <param name="Totals">One entry per day that has a total.</param>
public sealed record AvailabilityTotalsResponse(int Days, IReadOnlyList<AvailabilityDailyTotalResponse> Totals)
{
	#region Constants
	/// <summary>
	/// The days the totals are kept, which is the longest period the report can look back and the one it offers by default. The server
	/// holds the same number as <c>AvailabilityThresholds.TotalsRetentionDays</c>; a test keeps the two equal, because the admin app cannot reference the domain.
	/// </summary>
	public const int RetentionDays = 30;
	#endregion
}
