namespace ParkingTracker.Domain.Features.OccupiedSpaces.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The limits of sharing the exact space of a parked car (ADR-0054), in one place because the phone, the server and the privacy
///              notice must state the same numbers.
/// </summary>
public static class OccupiedSpaceRules
{
	#region Constants
	/// <summary>
	/// The version of the privacy notice the app shows before a driver consents: the date of the notice.
	/// </summary>
	public const string NoticeVersion = "2026-12-23";

	/// <summary>
	/// The hours after which a space without news is no longer shown as occupied.
	/// </summary>
	public const int MaximumAgeHours = 72;

	/// <summary>
	/// The most times an account may take another space in an hour, so that one account cannot paint a street.
	/// </summary>
	public const int MaximumChangesPerHour = 10;

	/// <summary>
	/// How far a confirmed position may be from a published space to be that space, in units of the map projection (about 0.63 metres in
	/// Brussels). It only absorbs rounding: the spaces themselves are metres apart.
	/// </summary>
	public const double MatchDistance = 1;
	#endregion

	#region Static Instances
	/// <summary>
	/// The time after which a space without news is no longer shown as occupied.
	/// </summary>
	public static readonly TimeSpan MaximumAge = TimeSpan.FromHours(MaximumAgeHours);

	/// <summary>
	/// The versions of the privacy notice a consent still counts under.
	/// </summary>
	private static readonly HashSet<string> AcceptedNoticeVersions = new(StringComparer.Ordinal) { NoticeVersion };
	#endregion

	#region Public Methods
	/// <summary>
	/// Tells whether a consent under a version of the notice counts.
	/// </summary>
	/// <param name="noticeVersion">The version the driver was shown, or <see langword="null"/> for none.</param>
	/// <returns><see langword="true"/> when the version describes the sharing as it is today.</returns>
	public static bool AcceptsNotice(string? noticeVersion)
	{
		return noticeVersion is not null && AcceptedNoticeVersions.Contains(noticeVersion);
	}

	/// <summary>
	/// Calculates when a space that is confirmed now stops being shown. The moment is rounded up to a whole hour, so the stored row does not
	/// tell the minute at which the car parked.
	/// </summary>
	/// <param name="now">The current moment.</param>
	/// <returns>The end, in UTC, between 72 and 73 hours from now.</returns>
	public static DateTimeOffset ExpiryFrom(DateTimeOffset now)
	{
		var end = now.ToUniversalTime() + MaximumAge;
		var sinceHour = end.Ticks % TimeSpan.TicksPerHour;
		return sinceHour == 0 ? end : end.AddTicks(TimeSpan.TicksPerHour - sinceHour);
	}
	#endregion
}
