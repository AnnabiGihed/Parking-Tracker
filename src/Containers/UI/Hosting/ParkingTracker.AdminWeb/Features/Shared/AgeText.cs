using System.Globalization;
using ParkingTracker.AdminWeb.Resources;

namespace ParkingTracker.AdminWeb.Features.Shared;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Words for how long ago something happened, for the freshness board and the run lists ("never", "just now", "5 min ago", "3 h ago",
///              "2 d ago" in English), written in the language of the app. The age is text, so it reads the same without colour.
/// </summary>
public static class AgeText
{
	#region Public Methods
	/// <summary>
	/// Describes how long ago a moment was.
	/// </summary>
	/// <param name="moment">The moment, or <see langword="null"/> when it never happened.</param>
	/// <param name="now">The current moment.</param>
	/// <returns>The words; a moment in the future reads as "just now".</returns>
	public static string Of(DateTimeOffset? moment, DateTimeOffset now)
	{
		if (moment is null)
		{
			return SharedTexts.AgeNever;
		}

		var age = now - moment.Value;
		if (age < TimeSpan.FromMinutes(1))
		{
			return SharedTexts.AgeJustNow;
		}

		if (age < TimeSpan.FromHours(1))
		{
			return ResourceText.Format(SharedTexts.AgeMinutes, (int)age.TotalMinutes);
		}

		return age < TimeSpan.FromDays(1)
			? ResourceText.Format(SharedTexts.AgeHours, (int)age.TotalHours)
			: ResourceText.Format(SharedTexts.AgeDays, (int)age.TotalDays);
	}

	/// <summary>
	/// Formats a moment for a table: UTC, to the minute.
	/// </summary>
	/// <param name="moment">The moment, or <see langword="null"/>.</param>
	/// <returns>The text, or a dash when there is none.</returns>
	public static string Stamp(DateTimeOffset? moment)
	{
		return moment is null ? "-" : moment.Value.UtcDateTime.ToString("yyyy-MM-dd HH:mm 'UTC'", CultureInfo.InvariantCulture); // not-user-text: a date format, the same in every language
	}
	#endregion
}
