namespace ParkingTracker.Domain.Features.Availability.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The numbers of ADR-0045 (the owner's answers to its questions 1, 2 and 6) in one place, so a threshold is changed in one
///              line and read by the evaluation, the ledger, the routes and the clean-up alike.
/// </summary>
public static class AvailabilityThresholds
{
	#region Constants
	/// <summary>
	/// The length of a bucket in minutes. Brussels is a whole number of hours away from UTC, so buckets aligned on Brussels time and on UTC are the same.
	/// </summary>
	public const int BucketMinutes = 10;

	/// <summary>
	/// The number of closed buckets an evaluation reads: 30 minutes.
	/// </summary>
	public const int WindowBuckets = 3;

	/// <summary>
	/// The number of newest closed buckets in which the newest departure must lie: a state lasts at most 20 minutes after the last departure.
	/// </summary>
	public const int FreshBuckets = 2;

	/// <summary>
	/// The fewest distinct <c>Left</c> contributors in the window (k): below it a segment is not available.
	/// </summary>
	public const int MinimumLeft = 3;

	/// <summary>
	/// The fewest opted-in accounts seen in the activity window before anything is published anywhere.
	/// </summary>
	public const int MinimumOptedInAccounts = 50;

	/// <summary>
	/// The days an opted-in account counts as seen after its last sign-in or refresh.
	/// </summary>
	public const int ActivityDays = 30;

	/// <summary>
	/// The days an account waits after its creation before its events count.
	/// </summary>
	public const int MinimumAccountAgeDays = 7;

	/// <summary>
	/// The minutes the ledger remembers one contribution: one <c>Parked</c> and one <c>Left</c> per account and segment in this time.
	/// </summary>
	public const int LedgerMinutes = 30;

	/// <summary>
	/// The hours a counter row is kept before the hourly job deletes it.
	/// </summary>
	public const int CountRetentionHours = 24;

	/// <summary>
	/// The days a daily total is kept.
	/// </summary>
	public const int TotalsRetentionDays = 30;

	/// <summary>
	/// The most events one account may send per hour; the rate limit policy <c>availability</c> enforces it.
	/// </summary>
	public const int EventsPerAccountPerHour = 20;
	#endregion

	#region Static Instances
	/// <summary>
	/// The length of a bucket.
	/// </summary>
	public static readonly TimeSpan Bucket = TimeSpan.FromMinutes(BucketMinutes);

	/// <summary>
	/// The time the ledger remembers a contribution.
	/// </summary>
	public static readonly TimeSpan LedgerWindow = TimeSpan.FromMinutes(LedgerMinutes);

	/// <summary>
	/// The age after which a counter row is deleted.
	/// </summary>
	public static readonly TimeSpan CountRetention = TimeSpan.FromHours(CountRetentionHours);
	#endregion
}
