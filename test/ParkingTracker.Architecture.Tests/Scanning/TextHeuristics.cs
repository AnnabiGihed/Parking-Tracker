using System.Text.RegularExpressions;

namespace ParkingTracker.Architecture.Tests.Scanning;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The shared judgement of the scanners: whether a text reads as words for a user, and whether a line carries the marker that exempts it on purpose.
/// </summary>
public static partial class TextHeuristics
{
	#region Static Instances
	/// <summary>
	/// The marker that says a text on the line is not shown to a user; it must be followed by a reason.
	/// </summary>
	public const string MarkerName = "not-user-text:";
	#endregion

	#region Public Methods
	/// <summary>
	/// Tells whether the text holds two or more words of letters separated by a space and does not look like a URL, a path or a format string.
	/// </summary>
	/// <param name="text">The text to judge.</param>
	/// <returns><see langword="true"/> when the text reads as a sentence.</returns>
	public static bool HasTwoWords(string text)
	{
		return !LooksTechnical(text) && TwoWordsPattern().IsMatch(text);
	}

	/// <summary>
	/// Tells whether the text holds a letter and does not look like a URL, a MIME type, a path or a format string.
	/// </summary>
	/// <param name="text">The text to judge.</param>
	/// <returns><see langword="true"/> when the text has a letter and is not technical.</returns>
	public static bool HasLetterAndIsNotTechnical(string text)
	{
		return !LooksTechnical(text) && text.Any(char.IsLetter);
	}

	/// <summary>
	/// Tells whether a line carries the marker comment with a reason.
	/// </summary>
	/// <param name="line">The line to read.</param>
	/// <returns><see langword="true"/> when the line is marked as not a user text.</returns>
	public static bool IsMarked(string line)
	{
		return MarkerPattern().IsMatch(line);
	}

	/// <summary>
	/// Counts the lines of a source that carry the marker comment.
	/// </summary>
	/// <param name="source">The text of the file.</param>
	/// <returns>The number of marked lines.</returns>
	public static int CountMarkers(string source)
	{
		return source.Split('\n').Count(IsMarked);
	}
	#endregion

	#region Private Methods
	/// <summary>
	/// Tells whether a text starts like a path, a URL or a format string, or is a MIME type.
	/// </summary>
	/// <param name="text">The text to judge.</param>
	/// <returns><see langword="true"/> when the text is technical.</returns>
	private static bool LooksTechnical(string text)
	{
		var trimmed = text.TrimStart();
		return trimmed.StartsWith('/')
			|| trimmed.StartsWith('{')
			|| trimmed.StartsWith("http", StringComparison.OrdinalIgnoreCase)
			|| MimeTypePattern().IsMatch(trimmed);
	}

	/// <summary>
	/// Gets the pattern of two words of letters separated by a space.
	/// </summary>
	/// <returns>The compiled pattern.</returns>
	[GeneratedRegex(@"\p{L}+ +\p{L}+", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
	private static partial Regex TwoWordsPattern();

	/// <summary>
	/// Gets the pattern of a MIME type such as <c>application/json</c>.
	/// </summary>
	/// <returns>The compiled pattern.</returns>
	[GeneratedRegex(@"^[\w.+-]+/[\w.+-]+$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
	private static partial Regex MimeTypePattern();

	/// <summary>
	/// Gets the pattern of the marker comment, in C#, script or Razor syntax, followed by a reason.
	/// </summary>
	/// <returns>The compiled pattern.</returns>
	[GeneratedRegex(@"(?://|@\*)\s*not-user-text:\s*\S", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
	private static partial Regex MarkerPattern();
	#endregion
}
