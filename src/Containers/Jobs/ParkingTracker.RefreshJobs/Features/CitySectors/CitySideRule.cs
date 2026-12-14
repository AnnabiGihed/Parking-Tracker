using System.Text.RegularExpressions;

namespace ParkingTracker.RefreshJobs.Features.CitySectors;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Turns one cell of a City of Brussels sector document (the house numbers of one side of a street) into the rule syntax the
///              phone reads: an empty text for the whole side, <c>hors</c> for a side outside the sector, <c>1-13</c>, <c>59 à fin</c> or
///              <c>a et b</c> for numbers, or <c>check: text</c> when the cell is a condition in words that the app can only answer with
///              "check the signs". It is the C# port of <c>clean_value</c> of the former Python builder (<c>build_city_sectors.py</c>, deleted) (ADR-0043 step 11) and
///              keeps its results byte for byte, which the tests prove against the published City sectors.
/// </summary>
public static partial class CitySideRule
{
	#region Constants
	/// <summary>
	/// The prefix of a cell that is a condition in words.
	/// </summary>
	public const string CheckPrefix = "check:";

	/// <summary>
	/// The word that marks a side outside the sector.
	/// </summary>
	private const string Outside = "hors";

	/// <summary>
	/// The suffix of a range that runs to the end of the street, in French.
	/// </summary>
	private const string ToTheEnd = " à fin"; // not-user-text: French wording of the municipality data that the parser reads, not shown

	/// <summary>
	/// The number of a house with its optional letter, for example <c>12</c> or <c>57b</c>.
	/// </summary>
	private const string Number = @"\d+\s?[A-Za-z]?";
	#endregion

	#region Static Instances
	/// <summary>
	/// The words that mean the whole side, written instead of leaving the cell empty.
	/// </summary>
	private static readonly string[] WholeSideWords = ["impair", "impairs", "pair", "pairs"];
	#endregion

	#region Public Methods
	/// <summary>
	/// Cleans the text of one cell.
	/// </summary>
	/// <param name="cell">The text of the cell, as read from the document.</param>
	/// <returns>The rule: an empty text, <c>hors</c>, numbers joined by <c>et</c>, or <c>check:</c> followed by the cell.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="cell"/> is <see langword="null"/>.</exception>
	public static string Clean(string cell)
	{
		ArgumentNullException.ThrowIfNull(cell);
		var text = Blanks().Replace(cell, " ").Trim(' ', '/');
		text = NumberRange().Replace(text, "${first}-${second}");
		text = DutchDuplicate().Replace(text, string.Empty).Trim();
		if (text.Length == 0 || IsWholeSideWord(text))
		{
			return string.Empty;
		}

		if (text.StartsWith(Outside, StringComparison.OrdinalIgnoreCase))
		{
			return Outside;
		}

		var rules = new List<string>();
		foreach (var part in AndSeparator().Split(text))
		{
			var rule = CleanPart(part.Trim());
			if (rule is null)
			{
				return CheckPrefix + " " + text;
			}

			rules.Add(rule);
		}

		return string.Join(" et ", rules);
	}

	/// <summary>
	/// Tells whether a rule is a condition in words.
	/// </summary>
	/// <param name="rule">The rule, as <see cref="Clean(string)"/> returns it.</param>
	/// <returns><see langword="true"/> when the rule starts with <c>check:</c>.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="rule"/> is <see langword="null"/>.</exception>
	public static bool IsCheck(string rule)
	{
		ArgumentNullException.ThrowIfNull(rule);
		return rule.StartsWith(CheckPrefix, StringComparison.Ordinal);
	}

	/// <summary>
	/// Tells whether a rule lists three or more house numbers, which mixes odd and even numbers (squares), so it applies to both sides.
	/// </summary>
	/// <param name="rule">The rule, as <see cref="Clean(string)"/> returns it.</param>
	/// <returns><see langword="true"/> for <c>7 et 8 et 9</c> and longer lists.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="rule"/> is <see langword="null"/>.</exception>
	public static bool IsMixedList(string rule)
	{
		ArgumentNullException.ThrowIfNull(rule);
		return MixedList().IsMatch(rule);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Tells whether a text is one of the words that stand for the whole side.
	/// </summary>
	/// <param name="text">The cleaned text.</param>
	/// <returns><see langword="true"/> for <c>impair</c>, <c>pair</c> and their plurals.</returns>
	private static bool IsWholeSideWord(string text)
	{
		return WholeSideWords.Contains(text.ToLowerInvariant(), StringComparer.Ordinal);
	}

	/// <summary>
	/// Cleans one part of a cell, the part between two <c>et</c>.
	/// </summary>
	/// <param name="part">The part.</param>
	/// <returns>The rule of the part, or <see langword="null"/> when it is not plain numbers.</returns>
	private static string? CleanPart(string part)
	{
		var range = RangeOfNumbers().Match(part);
		if (range.Success)
		{
			return WithoutSpaces(range.Groups["first"].Value) + "-" + WithoutSpaces(range.Groups["second"].Value);
		}

		var toTheEnd = RangeToTheEnd().Match(part);
		if (toTheEnd.Success)
		{
			return WithoutSpaces(toTheEnd.Groups["first"].Value) + ToTheEnd;
		}

		if (SingleNumber().IsMatch(part))
		{
			return WithoutSpaces(part);
		}

		return ListOfNumbers().IsMatch(part)
			? string.Join(" et ", ListSeparator().Split(part).Select(number => number.Trim()))
			: null;
	}

	/// <summary>
	/// Removes the spaces of a number, so <c>57 b</c> becomes <c>57b</c>.
	/// </summary>
	/// <param name="number">The number.</param>
	/// <returns>The number without spaces.</returns>
	private static string WithoutSpaces(string number)
	{
		return number.Replace(" ", string.Empty, StringComparison.Ordinal);
	}

	/// <summary>
	/// Matches a run of blanks.
	/// </summary>
	/// <returns>The regular expression.</returns>
	[GeneratedRegex(@"\s+", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
	private static partial Regex Blanks();

	/// <summary>
	/// Matches a cell that is two words around a hyphen, so the spaces around the hyphen are removed.
	/// </summary>
	/// <returns>The regular expression.</returns>
	[GeneratedRegex(@"^(?<first>\S+)\s*-\s*(?<second>\S+)$", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
	private static partial Regex NumberRange();

	/// <summary>
	/// Matches the Dutch words the document repeats after a slash, up to the end of the cell.
	/// </summary>
	/// <returns>The regular expression.</returns>
	[GeneratedRegex(@"\s*/\s*(tot\s+einde|buiten\s+zone|oneven|even)\b.*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
	private static partial Regex DutchDuplicate();

	/// <summary>
	/// Splits a cell on the word <c>et</c>.
	/// </summary>
	/// <returns>The regular expression.</returns>
	[GeneratedRegex(@"\s+et\s+", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
	private static partial Regex AndSeparator();

	/// <summary>
	/// Matches a range of two house numbers.
	/// </summary>
	/// <returns>The regular expression.</returns>
	[GeneratedRegex($@"^(?<first>{Number})\s*-\s*(?<second>{Number})$", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
	private static partial Regex RangeOfNumbers();

	/// <summary>
	/// Matches a range that runs to the end of the street.
	/// </summary>
	/// <returns>The regular expression.</returns>
	[GeneratedRegex($@"^(?<first>{Number})\s*(?:à|a)\s*fin$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
	private static partial Regex RangeToTheEnd();

	/// <summary>
	/// Matches one house number.
	/// </summary>
	/// <returns>The regular expression.</returns>
	[GeneratedRegex($"^({Number})$", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
	private static partial Regex SingleNumber();

	/// <summary>
	/// Matches house numbers separated by commas or ampersands.
	/// </summary>
	/// <returns>The regular expression.</returns>
	[GeneratedRegex(@"^\d+[A-Za-z]?(\s*[,&]\s*\d+[A-Za-z]?)+$", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
	private static partial Regex ListOfNumbers();

	/// <summary>
	/// Splits a list of house numbers.
	/// </summary>
	/// <returns>The regular expression.</returns>
	[GeneratedRegex("[,&]", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
	private static partial Regex ListSeparator();

	/// <summary>
	/// Matches a cleaned list of three or more numbers.
	/// </summary>
	/// <returns>The regular expression.</returns>
	[GeneratedRegex(@"^\d+[a-z]?( et \d+[a-z]?){2,}$", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
	private static partial Regex MixedList();
	#endregion
}
