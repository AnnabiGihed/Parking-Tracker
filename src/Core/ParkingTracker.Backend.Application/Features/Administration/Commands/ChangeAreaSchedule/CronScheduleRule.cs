using System.Globalization;

namespace ParkingTracker.Backend.Application.Features.Administration.Commands.ChangeAreaSchedule;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The rule a cron expression must meet before an admin may store it as a refresh schedule: exactly five numeric fields
///              (minute, hour, day of month, month, day of week) and no run closer than <see cref="MinimumGapMinutes"/> minutes. Pure and
///              without a clock. A fixed shape keeps Hangfire from ever being handed an expression it refuses, which would make the
///              synchronization fail again at every start.
/// </summary>
/// <remarks>
/// A field is <c>*</c> or a comma list of <c>n</c>, <c>a-b</c> (a not above b), <c>*/s</c> or <c>a-b/s</c> (s at least 1), all inside the range of
/// the field; month and day names, <c>?</c>, <c>L</c>, <c>W</c> and <c>#</c> are not accepted. The interval check is conservative: it expands only the
/// minute field and refuses the expression when two consecutive minutes of the hour, the wrap from the last minute to the first of the next
/// hour included, are closer than the minimum, whatever the hour, day and month fields say. An expression with one minute passes, because it
/// runs at most once an hour.
/// </remarks>
public static class CronScheduleRule
{
	#region Constants
	/// <summary>
	/// The smallest gap between two runs, in minutes.
	/// </summary>
	public const int MinimumGapMinutes = 5;

	/// <summary>
	/// The number of fields of an expression.
	/// </summary>
	private const int FieldCount = 5;

	/// <summary>
	/// The minutes in an hour, for the wrap gap.
	/// </summary>
	private const int MinutesPerHour = 60;
	#endregion

	#region Static Instances
	/// <summary>
	/// The lowest and highest value of each field, in the order minute, hour, day of month, month, day of week.
	/// </summary>
	private static readonly (int Low, int High)[] Ranges = [(0, 59), (0, 23), (1, 31), (1, 12), (0, 7)];
	#endregion

	#region Public Methods
	/// <summary>
	/// Checks an expression.
	/// </summary>
	/// <param name="cron">The cron expression, in Europe/Brussels time.</param>
	/// <param name="problem">The reason in words when the expression is refused; <see langword="null"/> when it is accepted.</param>
	/// <returns><see langword="true"/> when the expression meets the rule.</returns>
	public static bool IsValid(string? cron, out string? problem)
	{
		problem = null;
		var fields = (cron ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries);
		if (fields.Length != FieldCount)
		{
			problem = "The cron expression needs exactly five fields: minute, hour, day of month, month and day of week.";
			return false;
		}

		var minutes = new SortedSet<int>();
		for (var index = 0; index < FieldCount; index++)
		{
			var values = new SortedSet<int>();
			if (!TryExpand(fields[index], Ranges[index].Low, Ranges[index].High, values))
			{
				problem = $"Field {index + 1} of the cron expression is not valid: use numbers, ranges, lists and steps inside {Ranges[index].Low}-{Ranges[index].High}.";
				return false;
			}

			if (index == 0)
			{
				minutes = values;
			}
		}

		if (SmallestGap(minutes) < MinimumGapMinutes)
		{
			problem = $"The cron expression runs more often than once every {MinimumGapMinutes} minutes.";
			return false;
		}

		return true;
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Expands a field into the values it holds.
	/// </summary>
	/// <param name="field">The field.</param>
	/// <param name="low">The lowest value of the field.</param>
	/// <param name="high">The highest value of the field.</param>
	/// <param name="values">Receives the values.</param>
	/// <returns><see langword="true"/> when the field is valid.</returns>
	private static bool TryExpand(string field, int low, int high, SortedSet<int> values)
	{
		return field.Split(',').All(item => TryExpandItem(item, low, high, values));
	}

	/// <summary>
	/// Expands one item of a list: <c>*</c>, <c>n</c>, <c>a-b</c>, <c>*/s</c> or <c>a-b/s</c>.
	/// </summary>
	/// <param name="item">The item.</param>
	/// <param name="low">The lowest value of the field.</param>
	/// <param name="high">The highest value of the field.</param>
	/// <param name="values">Receives the values.</param>
	/// <returns><see langword="true"/> when the item is valid.</returns>
	private static bool TryExpandItem(string item, int low, int high, SortedSet<int> values)
	{
		var parts = item.Split('/');
		if (parts.Length > 2)
		{
			return false;
		}

		var step = 1;
		if (parts.Length == 2 && (!TryNumber(parts[1], out step) || step < 1))
		{
			return false;
		}

		int from;
		int to;
		var range = parts[0].Split('-');
		if (string.Equals(parts[0], "*", StringComparison.Ordinal))
		{
			(from, to) = (low, high);
		}
		else if (range.Length == 1 && parts.Length == 1 && TryNumber(range[0], out from))
		{
			to = from;
		}
		else if (range.Length == 2 && TryNumber(range[0], out from) && TryNumber(range[1], out to))
		{
			// A range, with or without a step.
		}
		else
		{
			return false;
		}

		if (from < low || to > high || from > to)
		{
			return false;
		}

		for (var value = from; value <= to; value += step)
		{
			_ = values.Add(value);
		}

		return true;
	}

	/// <summary>
	/// Reads a non-negative whole number made of digits only.
	/// </summary>
	/// <param name="text">The text.</param>
	/// <param name="number">The number.</param>
	/// <returns><see langword="true"/> when the text is such a number.</returns>
	private static bool TryNumber(string text, out int number)
	{
		number = 0;
		return text.Length is > 0 and <= 3
			&& text.All(char.IsAsciiDigit)
			&& int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out number);
	}

	/// <summary>
	/// Finds the smallest gap between consecutive minutes, the wrap to the next hour included.
	/// </summary>
	/// <param name="minutes">The minutes of the hour, sorted.</param>
	/// <returns>The smallest gap; a large value when there is one minute.</returns>
	private static int SmallestGap(SortedSet<int> minutes)
	{
		if (minutes.Count < 2)
		{
			return MinutesPerHour;
		}

		var gap = MinutesPerHour - minutes.Max + minutes.Min;
		var previous = minutes.Min;
		foreach (var minute in minutes.Skip(1))
		{
			gap = Math.Min(gap, minute - previous);
			previous = minute;
		}

		return gap;
	}
	#endregion
}
