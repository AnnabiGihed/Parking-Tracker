using System.Globalization;
using ParkingTracker.Application.Resources;

namespace ParkingTracker.Application.Features.CarParks.Texts;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Writes what the app says about a car that it thinks is in a car park (ADR-0055), in the language of the user. The
///              notification, the message on screen and the Car tab share these words, so that a guess never sounds certain in one of them.
/// </summary>
public static class CarParkTextFormatter
{
	#region Public Methods
	/// <summary>
	/// Says that the car was parked, probably in a car park.
	/// </summary>
	/// <param name="name">The name of the car park, or <see langword="null"/> when it is not known which one.</param>
	/// <returns>The sentence, for a title or a message.</returns>
	public static string ProbablyParked(string? name)
	{
		return string.IsNullOrEmpty(name) ? CarTexts.CarParkParked : Fill(CarTexts.CarParkParkedNamed, name);
	}

	/// <summary>
	/// Says that the rules of the street apply only when the car is on the street after all.
	/// </summary>
	/// <param name="rules">What the app says about parking on the street there.</param>
	/// <returns>The sentence.</returns>
	public static string OnlyOnStreet(string rules)
	{
		return Fill(CarTexts.CarParkOnlyOnStreet, rules);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Puts a value in a text of the resources.
	/// </summary>
	/// <param name="template">The text, with a place for the value.</param>
	/// <param name="value">The value.</param>
	/// <returns>The full text.</returns>
	private static string Fill(string template, string value) => string.Format(CultureInfo.CurrentCulture, template, value);
	#endregion
}
