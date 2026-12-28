using System.Runtime.InteropServices;

namespace ParkingTracker.Domain.Features.PaidHours.ValueObjects;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : An instant seen on the clocks of Brussels, whatever the time zone of the phone.
/// </summary>
/// <param name="Date">The calendar date in Brussels.</param>
/// <param name="Day">The weekday in Brussels.</param>
/// <param name="MinuteOfDay">Minutes since midnight in Brussels.</param>
[StructLayout(LayoutKind.Auto)]
public readonly record struct BrusselsTime(DateOnly Date, DayOfWeek Day, int MinuteOfDay)
{
	#region Constants
	/// <summary>
	/// Number of minutes in an hour.
	/// </summary>
	internal const int MinutesPerHour = 60;

	/// <summary>
	/// Number of minutes in a day without a change of the clocks.
	/// </summary>
	internal const int MinutesPerDay = 24 * MinutesPerHour;

	/// <summary>
	/// IANA identifier of the Brussels time zone, known on Android, Linux, macOS and current Windows.
	/// </summary>
	private const string IanaZoneId = "Europe/Brussels";

	/// <summary>
	/// Windows identifier of the same time zone, tried when the platform does not know the IANA identifier.
	/// </summary>
	private const string WindowsZoneId = "Romance Standard Time"; // not-user-text: time zone identifier of the platform
	#endregion

	#region Static Instances
	/// <summary>
	/// The Brussels time zone: found by its IANA identifier, otherwise by its Windows identifier. When the platform knows
	/// neither, using this type fails with an <see cref="InvalidOperationException"/> rather than guessing an offset.
	/// </summary>
	public static readonly TimeZoneInfo Zone = ResolveZone();
	#endregion

	#region Factory Methods
	/// <summary>
	/// Converts an instant to Brussels time.
	/// </summary>
	/// <param name="instant">Instant to convert to Brussels local time.</param>
	/// <returns>The date, weekday and minute of the day in Brussels.</returns>
	public static BrusselsTime At(DateTimeOffset instant)
	{
		var local = TimeZoneInfo.ConvertTime(instant, Zone);
		return new BrusselsTime(DateOnly.FromDateTime(local.DateTime), local.DayOfWeek, (local.Hour * MinutesPerHour) + local.Minute);
	}

	/// <summary>
	/// Gets the instant at which the clocks of Brussels show a time of day on a date.
	/// </summary>
	/// <param name="date">The calendar date in Brussels.</param>
	/// <param name="minuteOfDay">Minutes since midnight, 0 to 1439.</param>
	/// <returns>
	/// The instant with the offset of Brussels on that day. A time that the clocks skip when summer time begins is moved one hour
	/// later.
	/// </returns>
	internal static DateTimeOffset InstantOf(DateOnly date, int minuteOfDay)
	{
		var local = date.ToDateTime(TimeOnly.MinValue).AddMinutes(minuteOfDay);
		if (Zone.IsInvalidTime(local))
		{
			local = local.AddHours(1);
		}

		return new DateTimeOffset(local, Zone.GetUtcOffset(local));
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Resolves the Brussels time zone on the identifier the platform knows.
	/// </summary>
	/// <returns>The Brussels time zone.</returns>
	private static TimeZoneInfo ResolveZone()
	{
		if (TimeZoneInfo.TryFindSystemTimeZoneById(IanaZoneId, out var zone) || TimeZoneInfo.TryFindSystemTimeZoneById(WindowsZoneId, out zone))
		{
			return zone;
		}

		throw new InvalidOperationException($"The time zone '{IanaZoneId}' ('{WindowsZoneId}' on Windows) is not available on this device.");
	}
	#endregion
}
