using System.Globalization;
using System.Text;
using ParkingTracker.Application.Features.SpotDecisions.Texts;
using ParkingTracker.Domain.Features.Cars.ValueObjects.Timers;
using ParkingTracker.ViewModels.Features.Shared;
using ParkingTracker.ViewModels.Resources;

namespace ParkingTracker.ViewModels.Features.Car;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : Writes the parking timer: the time left in the compact form of the badge and the ring (<c>1:05</c>), in words, and the
///              line under the ring. Pure code, so that the texts are tested without a screen.
/// </summary>
public static class TimerText
{
	#region Static Instances
	/// <summary>
	/// The format of the end of the timer, parsed once because it is written on every refresh.
	/// </summary>
	private static readonly CompositeFormat EndsAtFormat = CompositeFormat.Parse(CarTabTexts.EndsAt);
	#endregion

	#region Public Methods
	/// <summary>
	/// Writes a time left in the compact form of the tab badge and the ring, for example <c>0:28</c> or <c>1:05</c>; a time that is up is
	/// written as <c>0:00</c>.
	/// </summary>
	/// <param name="left">The time left.</param>
	/// <returns>The text.</returns>
	public static string Compact(TimeSpan left)
	{
		var positive = left < TimeSpan.Zero ? TimeSpan.Zero : left;
		return string.Create(CultureInfo.InvariantCulture, $"{(int)positive.TotalHours}:{positive.Minutes:00}");
	}

	/// <summary>
	/// Writes a time left in words, for the accessible name of the Car tab, for example <c>28 minutes</c> or <c>1 hour 5 minutes</c>.
	/// </summary>
	/// <param name="left">The time left.</param>
	/// <returns>The text; <c>less than a minute</c> below one minute.</returns>
	public static string Spoken(TimeSpan left)
	{
		var hours = (int)left.TotalHours;
		var minutes = left.Minutes;
		if (hours == 0 && minutes <= 0)
		{
			return "less than a minute";
		}

		var hourText = Count(hours, "hour");
		var minuteText = Count(minutes, "minute");
		return string.Join(' ', new[] { hourText, minuteText }.Where(part => part.Length > 0));
	}

	/// <summary>
	/// Writes a count with its unit in the singular or the plural.
	/// </summary>
	/// <param name="count">The count; zero gives an empty text.</param>
	/// <param name="unit">The unit in the singular, for example <c>hour</c>.</param>
	/// <returns>The text, for example <c>1 hour</c> or <c>2 hours</c>.</returns>
	private static string Count(int count, string unit)
	{
		if (count == 0)
		{
			return string.Empty;
		}

		return count == 1 ? $"1 {unit}" : $"{count} {unit}s";
	}

	/// <summary>
	/// Writes the line beside the ring of the Car tab: when the paid time ends, or that it is over.
	/// </summary>
	/// <param name="timer">The running timer.</param>
	/// <param name="now">The current moment.</param>
	/// <param name="localZone">The phone's time zone. The end is converted into it, because a timer read back from the store is
	/// in UTC, and a timer of up to a day may end after a change to or from summer time.</param>
	/// <returns>"Ends at 11:05", or "Your parking time is over." once the end passed.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="timer"/> or <paramref name="localZone"/> is
	/// <see langword="null"/>.</exception>
	public static string EndsAt(ParkingTimer timer, DateTimeOffset now, TimeZoneInfo localZone)
	{
		ArgumentNullException.ThrowIfNull(timer);
		ArgumentNullException.ThrowIfNull(localZone);
		return timer.Remaining(now) > TimeSpan.Zero
			? string.Format(CultureInfo.InvariantCulture, EndsAtFormat, ClockText.ShortTime(TimeZoneInfo.ConvertTime(timer.End, localZone)))
			: TimerTextFormatter.Body(ReminderKind.End, 0, string.Empty, CultureInfo.CurrentUICulture);
	}

	/// <summary>
	/// Writes how long a timer was set for, for the message after it started.
	/// </summary>
	/// <param name="minutes">The length in minutes.</param>
	/// <returns>"30 min", "2 h" or "1 h 30 min".</returns>
	public static string Length(int minutes)
	{
		if (minutes < 60)
		{
			return $"{minutes} min";
		}

		var rest = minutes % 60;
		return rest == 0 ? $"{minutes / 60} h" : $"{minutes / 60} h {rest} min";
	}
	#endregion
}
