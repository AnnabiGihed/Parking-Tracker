using System.Globalization;
using ParkingTracker.Application.Resources;

namespace ParkingTracker.Application.Features.SpotDecisions.Texts;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Reads a text of the <c>DecisionTexts</c> files by key for a culture. A key that is missing is a defect of the files,
///              which the parity tests catch, so it throws instead of showing a wrong text.
/// </summary>
internal static class DecisionTextLookup
{
	#region Internal Methods
	/// <summary>
	/// Gets a text.
	/// </summary>
	/// <param name="key">The key of the text.</param>
	/// <param name="culture">The language to read.</param>
	/// <returns>The text.</returns>
	/// <exception cref="InvalidOperationException">The key has no text.</exception>
	internal static string Get(string key, CultureInfo culture)
	{
		return Find(key, culture) ?? throw new InvalidOperationException($"The decision texts have no entry '{key}'.");
	}

	/// <summary>
	/// Gets a text that may be missing.
	/// </summary>
	/// <param name="key">The key of the text.</param>
	/// <param name="culture">The language to read.</param>
	/// <returns>The text, or <see langword="null"/> when the key has none.</returns>
	internal static string? Find(string key, CultureInfo culture)
	{
		return DecisionTexts.ResourceManager.GetString(key, culture);
	}
	#endregion
}
