using System.Text.RegularExpressions;

namespace ParkingTracker.Application.Features.Cars.Services.Widget;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Cuts the words of a parked car down to the street, because the widget shows on the home screen and must not show the
///              house number (ADR-0057).
/// </summary>
public static partial class CarWidgetStreet
{
	#region Constants
	/// <summary>
	/// The longest a pattern may run on one text. A busy phone can pause the app for more than 100 ms, and a pattern that runs out of
	/// time leaves the widget without an answer.
	/// </summary>
	private const int TimeoutMilliseconds = 1000;

	/// <summary>
	/// The shortest text that is taken for a street.
	/// </summary>
	private const int MinimumLength = 3;
	#endregion

	#region Public Methods
	/// <summary>
	/// Gets the street of a place in words: without house number, box, postal code and city. Numbers that are part of the name of a
	/// street, such as a date, stay.
	/// </summary>
	/// <param name="where">The place in words, or <see langword="null"/>.</param>
	/// <returns>The street; empty when the text is not clearly a street (empty, a zone name, a car park, coordinates).</returns>
	public static string From(string? where)
	{
		var text = (where ?? string.Empty).Trim();
		if (Coordinates().IsMatch(text))
		{
			return string.Empty;
		}

		var parts = text.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
		var first = Array.Find(parts, part => !BareNumber().IsMatch(part)) ?? string.Empty;
		var street = PostalCodeAndCity().Replace(first, string.Empty).Trim();
		street = Box().Replace(street, string.Empty).Trim();
		street = LeadingNumber().Replace(street, string.Empty).Trim();
		street = WithoutTrailingNumber(street);
		return IsStreet(street) ? street : string.Empty;
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Removes a house number at the end, unless the word before it shows that the number belongs to the name.
	/// </summary>
	/// <param name="street">The text.</param>
	/// <returns>The text without the number.</returns>
	private static string WithoutTrailingNumber(string street)
	{
		var shorter = TrailingNumber().Replace(street, string.Empty).Trim();
		return EndsInLinkingWord().IsMatch(shorter) ? street : shorter;
	}

	/// <summary>
	/// Tells whether what is left reads as a street.
	/// </summary>
	/// <param name="street">The text.</param>
	/// <returns><see langword="true"/> for a text with letters that is not a zone or a car park.</returns>
	private static bool IsStreet(string street) => street.Length >= MinimumLength && street.Any(char.IsLetter) && !NotAStreet().IsMatch(street);

	/// <summary>
	/// Matches a text of numbers and the signs of a position only.
	/// </summary>
	/// <returns>The pattern.</returns>
	[GeneratedRegex(@"^[\d\s.,;:°'""+\-]*[NS]?[\d\s.,;:°'""+\-]*[EOW]?$|\d+\.\d{3,}", RegexOptions.ExplicitCapture | RegexOptions.CultureInvariant, TimeoutMilliseconds)]
	private static partial Regex Coordinates();

	/// <summary>
	/// Matches a part that is only a house number.
	/// </summary>
	/// <returns>The pattern.</returns>
	[GeneratedRegex(@"^\d+\s?[A-Za-z]?([-/]\d+\s?[A-Za-z]?)*$", RegexOptions.ExplicitCapture | RegexOptions.CultureInvariant, TimeoutMilliseconds)]
	private static partial Regex BareNumber();

	/// <summary>
	/// Matches a Brussels postal code (1000 to 1299) at the end, with the city after it.
	/// </summary>
	/// <returns>The pattern.</returns>
	[GeneratedRegex(@"(^|\s+)(B-)?1[0-2]\d\d(\s+\p{L}[\p{L}\s'\-]*)?$", RegexOptions.ExplicitCapture | RegexOptions.CultureInvariant, TimeoutMilliseconds)]
	private static partial Regex PostalCodeAndCity();

	/// <summary>
	/// Matches a letter box at the end: "bte 4", "boîte 4" or "bus 4".
	/// </summary>
	/// <returns>The pattern.</returns>
	[GeneratedRegex(@"\s+(bte|boîte|boite|bus|box)\.?\s*\w+$", RegexOptions.ExplicitCapture | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, TimeoutMilliseconds)]
	private static partial Regex Box();

	/// <summary>
	/// Matches a house number written before a name. A number before a French or Dutch month belongs to a date in the name, as in
	/// "11 Novemberlaan" or "1 Meistraat", and is not matched.
	/// </summary>
	/// <returns>The pattern.</returns>
	[GeneratedRegex(@"^\d+[A-Za-z]?([-/]\d+[A-Za-z]?)*(\s+(bis|ter))?\s+(?!(janvier|février|mars|avril|mai|juin|juillet|août|septembre|octobre|novembre|décembre|januari|februari|maart|april|mei|juni|juli|augustus|september|oktober|november|december)(straat|laan|plein|square)?\b)(?=\p{L})", RegexOptions.ExplicitCapture | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, TimeoutMilliseconds)]
	private static partial Regex LeadingNumber();

	/// <summary>
	/// Matches a house number at the end: "12", "12A", "12 bis", "12-14" or "12/3".
	/// </summary>
	/// <returns>The pattern.</returns>
	[GeneratedRegex(@"\s+(n[°o]\.?\s*)?\d+(\s?([A-Za-z]|bis|ter))?(\s*[-/–]\s*\d+\s?[A-Za-z]?)*$", RegexOptions.ExplicitCapture | RegexOptions.CultureInvariant, TimeoutMilliseconds)]
	private static partial Regex TrailingNumber();

	/// <summary>
	/// Matches a French or Dutch linking word at the end, after which a number is part of the name ("Rue de 1830").
	/// </summary>
	/// <returns>The pattern.</returns>
	[GeneratedRegex(@"(^|\s)(de|du|des|d'|le|la|les|van|der|den)$", RegexOptions.ExplicitCapture | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, TimeoutMilliseconds)]
	private static partial Regex EndsInLinkingWord();

	/// <summary>
	/// Matches the name of a zone, a sector or a car park.
	/// </summary>
	/// <returns>The pattern.</returns>
	[GeneratedRegex(@"^(zone|secteur|sector|maille|area|p\+r)\b|\bparking\b", RegexOptions.ExplicitCapture | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, TimeoutMilliseconds)]
	private static partial Regex NotAStreet();
	#endregion
}
