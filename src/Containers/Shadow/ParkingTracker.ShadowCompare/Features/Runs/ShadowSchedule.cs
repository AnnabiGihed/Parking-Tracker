using ParkingTracker.ShadowCompare.Features.Points;

namespace ParkingTracker.ShadowCompare.Features.Runs;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The pure part of the schedule: when the next run is due, and which points a run takes. The rotation follows the clock
///              (the hours since the epoch), so a restart of the host continues where the previous run stopped, with no state kept.
/// </summary>
public static class ShadowSchedule
{
	#region Public Methods
	/// <summary>
	/// Finds the first run time after a moment.
	/// </summary>
	/// <param name="after">The moment.</param>
	/// <param name="options">The settings.</param>
	/// <param name="zone">The time zone of the hours.</param>
	/// <returns>The next run time, strictly after <paramref name="after"/>.</returns>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public static DateTimeOffset NextRun(DateTimeOffset after, ShadowOptions options, TimeZoneInfo zone)
	{
		ArgumentNullException.ThrowIfNull(options);
		ArgumentNullException.ThrowIfNull(zone);
		var local = TimeZoneInfo.ConvertTime(after, zone).DateTime.Date;
		for (var day = 0; day <= 2; day++)
		{
			for (var hour = options.FirstHour; hour <= options.LastHour; hour++)
			{
				var candidate = DateTime.SpecifyKind(local.AddDays(day).AddHours(hour).AddMinutes(options.MinuteOfHour), DateTimeKind.Unspecified);
				if (zone.IsInvalidTime(candidate))
				{
					continue;
				}

				var moment = new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(candidate, zone), TimeSpan.Zero);
				if (moment > after)
				{
					return moment;
				}
			}
		}

		throw new InvalidOperationException("The schedule has no run in the next two days.");
	}

	/// <summary>
	/// Takes the points of a run: the next ones in rotation.
	/// </summary>
	/// <param name="points">All committed points.</param>
	/// <param name="count">How many to take.</param>
	/// <param name="moment">The moment of the run.</param>
	/// <returns>At most <paramref name="count"/> distinct points, in rotation order.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="points"/> is <see langword="null"/>.</exception>
	public static IReadOnlyList<ShadowPoint> PointsOf(IReadOnlyList<ShadowPoint> points, int count, DateTimeOffset moment)
	{
		ArgumentNullException.ThrowIfNull(points);
		if (points.Count == 0 || count <= 0)
		{
			return [];
		}

		var take = Math.Min(count, points.Count);
		var start = (int)(HoursSinceEpoch(moment) * count % points.Count);
		return [.. Enumerable.Range(0, take).Select(index => points[(start + index) % points.Count])];
	}

	/// <summary>
	/// Counts the whole hours since the Unix epoch.
	/// </summary>
	/// <param name="moment">The moment.</param>
	/// <returns>The number of hours.</returns>
	public static long HoursSinceEpoch(DateTimeOffset moment) => moment.ToUnixTimeSeconds() / 3600;
	#endregion
}
