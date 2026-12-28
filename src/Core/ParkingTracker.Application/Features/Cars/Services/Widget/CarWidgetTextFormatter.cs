using System.Globalization;
using ParkingTracker.Application.Features.SpotDecisions.Texts;
using ParkingTracker.Application.Resources;
using ParkingTracker.Domain.Features.PaidHours.ValueObjects;

namespace ParkingTracker.Application.Features.Cars.Services.Widget;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Writes the home screen widget in the language of the user from the <c>CarWidgetTexts</c> files. Times are clock times in
///              Brussels, never a countdown, because the widget is not drawn again every minute.
/// </summary>
public static class CarWidgetTextFormatter
{
	#region Public Methods
	/// <summary>
	/// Writes the words of a content.
	/// </summary>
	/// <param name="content">What the widget says.</param>
	/// <param name="now">The current moment, which tells whether a time is today.</param>
	/// <param name="culture">The language to write in.</param>
	/// <returns>The words.</returns>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public static CarWidgetText Format(CarWidgetContent content, DateTimeOffset now, CultureInfo culture)
	{
		ArgumentNullException.ThrowIfNull(content);
		ArgumentNullException.ThrowIfNull(culture);
		var status = Text(content.State == CarWidgetState.Parked ? content.Status.ToString() : content.State.ToString(), culture);
		var time = TimeLine(content, now, culture);
		var parts = new[] { Text("Title", culture), content.Street, status, time };
		var description = string.Join(". ", parts.Where(part => part.Length > 0));
		return new CarWidgetText(content.Street, status, time, description);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Writes the time line, with the weekday only when the moment is not today.
	/// </summary>
	/// <param name="content">The content.</param>
	/// <param name="now">The current moment.</param>
	/// <param name="culture">The language.</param>
	/// <returns>The line, or an empty text.</returns>
	private static string TimeLine(CarWidgetContent content, DateTimeOffset now, CultureInfo culture)
	{
		if (content.TimeKind == CarWidgetTimeKind.None || content.TimeAt is not { } at)
		{
			return string.Empty;
		}

		var local = TimeZoneInfo.ConvertTime(at, BrusselsTime.Zone);
		var time = local.ToString("HH:mm", CultureInfo.InvariantCulture);
		if (BrusselsTime.At(at).Date != BrusselsTime.At(now).Date)
		{
			var day = DecisionTextLookup.Get(string.Create(CultureInfo.InvariantCulture, $"DayFull_{(int)local.DayOfWeek}"), culture);
			time = string.Format(culture, Text("DayTime", culture), day, time);
		}

		return string.Format(culture, Text(content.TimeKind.ToString(), culture), time);
	}

	/// <summary>
	/// Reads a text of the <c>CarWidgetTexts</c> files.
	/// </summary>
	/// <param name="key">The key of the text.</param>
	/// <param name="culture">The language to read.</param>
	/// <returns>The text.</returns>
	/// <exception cref="InvalidOperationException">The key has no text.</exception>
	private static string Text(string key, CultureInfo culture)
	{
		return CarWidgetTexts.ResourceManager.GetString(key, culture) ?? throw new InvalidOperationException($"The widget texts have no entry '{key}'.");
	}
	#endregion
}
