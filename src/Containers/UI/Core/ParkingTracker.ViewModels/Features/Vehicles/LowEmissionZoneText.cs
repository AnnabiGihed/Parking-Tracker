using System.Globalization;
using ParkingTracker.Domain.Features.LowEmissionZones.ValueObjects;
using ParkingTracker.ViewModels.Resources;

namespace ParkingTracker.ViewModels.Features.Vehicles;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Writes the answer of the low-emission zone check in the language of the screen: the sentence of the vehicle form, the
///              line with the day of the rules, and the short state of the vehicle row with its tone. Every state has words, so the
///              colour never carries the meaning alone.
/// </summary>
public static class LowEmissionZoneText
{
	#region Constants
	/// <summary>
	/// The long form of a day, for example <c>31 December 2027</c>.
	/// </summary>
	private const string DayFormat = "d MMMM yyyy"; // not-user-text: a date format, the month names follow the language
	#endregion

	#region Public Methods
	/// <summary>
	/// Writes the sentence of the form.
	/// </summary>
	/// <param name="access">The answer of the check.</param>
	/// <returns>The sentence.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="access"/> is <see langword="null"/>.</exception>
	public static string Sentence(LowEmissionAccess access)
	{
		ArgumentNullException.ThrowIfNull(access);
		return access.Outcome switch
		{
			LowEmissionOutcome.Allowed => access.Until is { } until ? With(VehicleTexts.LowEmissionAllowedUntil, until) : VehicleTexts.LowEmissionAllowed,
			LowEmissionOutcome.NotAllowed => VehicleTexts.LowEmissionNotAllowed,
			LowEmissionOutcome.Depends => VehicleTexts.LowEmissionDepends,
			_ => VehicleTexts.LowEmissionCannotTell,
		};
	}

	/// <summary>
	/// Writes the short state of the vehicle row.
	/// </summary>
	/// <param name="access">The answer of the check.</param>
	/// <returns>The short state.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="access"/> is <see langword="null"/>.</exception>
	public static string Row(LowEmissionAccess access)
	{
		ArgumentNullException.ThrowIfNull(access);
		return access.Outcome switch
		{
			LowEmissionOutcome.Allowed => access.Until is { } until ? With(VehicleTexts.LowEmissionRowAllowedUntil, until) : VehicleTexts.LowEmissionRowAllowed,
			LowEmissionOutcome.NotAllowed => VehicleTexts.LowEmissionRowNotAllowed,
			LowEmissionOutcome.Depends => VehicleTexts.LowEmissionRowDepends,
			_ => VehicleTexts.LowEmissionRowCannotTell,
		};
	}

	/// <summary>
	/// Names the tone of the vehicle row.
	/// </summary>
	/// <param name="access">The answer of the check.</param>
	/// <returns><c>free</c>, <c>pay</c>, <c>check</c> or <c>unknown</c>.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="access"/> is <see langword="null"/>.</exception>
	public static string Tone(LowEmissionAccess access)
	{
		ArgumentNullException.ThrowIfNull(access);
		return access.Outcome switch
		{
			LowEmissionOutcome.Allowed => "free",
			LowEmissionOutcome.NotAllowed => "pay",
			LowEmissionOutcome.Depends => "check",
			_ => "unknown",
		};
	}

	/// <summary>
	/// Writes the line with the day the rules were read.
	/// </summary>
	/// <param name="access">The answer of the check.</param>
	/// <returns>The line, or an empty text when the rules are not available.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="access"/> is <see langword="null"/>.</exception>
	public static string RulesOf(LowEmissionAccess access)
	{
		ArgumentNullException.ThrowIfNull(access);
		return access.RulesReadOn is { } readOn ? With(VehicleTexts.LowEmissionRulesOf, readOn) : string.Empty;
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Puts a day into a text.
	/// </summary>
	/// <param name="text">The text with a placeholder.</param>
	/// <param name="day">The day.</param>
	/// <returns>The text with the day in the long form of the language.</returns>
	private static string With(string text, DateOnly day)
	{
		var culture = CultureInfo.CurrentUICulture;
		return string.Format(culture, text, day.ToString(DayFormat, culture));
	}
	#endregion
}
