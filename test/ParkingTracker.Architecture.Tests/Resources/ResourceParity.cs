using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace ParkingTracker.Architecture.Tests.Resources;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Compares a translated <c>.resx</c> file with its neutral file: every key present with a non-empty value, no extra key, and the same <c>{n}</c> placeholders.
/// </summary>
public static partial class ResourceParity
{
	#region Public Methods
	/// <summary>
	/// Reads the string entries of a <c>.resx</c> document.
	/// </summary>
	/// <param name="resx">The XML text of the file.</param>
	/// <returns>The value of each entry by key; entries that carry a type or a MIME type (files, images) are left out.</returns>
	public static IReadOnlyDictionary<string, string> ReadEntries(string resx)
	{
		return XDocument.Parse(resx).Root!
			.Elements("data")
			.Where(data => data.Attribute("type") is null && data.Attribute("mimetype") is null)
			.ToDictionary(data => (string)data.Attribute("name")!, data => data.Element("value")?.Value ?? string.Empty, StringComparer.Ordinal);
	}

	/// <summary>
	/// Compares a translated file with the neutral file.
	/// </summary>
	/// <param name="neutral">The XML text of the neutral file.</param>
	/// <param name="translated">The XML text of the translated file.</param>
	/// <returns>One sentence per difference; empty when the files are in step.</returns>
	public static IReadOnlyList<string> Compare(string neutral, string translated)
	{
		var neutralEntries = ReadEntries(neutral);
		var translatedEntries = ReadEntries(translated);
		var problems = new List<string>();

		foreach (var (key, value) in neutralEntries)
		{
			if (!translatedEntries.TryGetValue(key, out var translation))
			{
				problems.Add($"{key}: missing");
			}
			else if (string.IsNullOrWhiteSpace(translation))
			{
				problems.Add($"{key}: empty");
			}
			else if (!Placeholders(value).SequenceEqual(Placeholders(translation)))
			{
				problems.Add($"{key}: placeholders differ");
			}
		}

		problems.AddRange(translatedEntries.Keys.Where(key => !neutralEntries.ContainsKey(key)).Select(key => $"{key}: not in the neutral file"));
		return problems;
	}
	#endregion

	#region Private Methods
	/// <summary>
	/// Lists the distinct placeholder numbers of a text, in order.
	/// </summary>
	/// <param name="text">The text to read.</param>
	/// <returns>The numbers, such as <c>0</c> and <c>1</c> for <c>{0} and {1:HH:mm}</c>.</returns>
	private static List<int> Placeholders(string text)
	{
		return PlaceholderPattern().Matches(text).Select(match => int.Parse(match.Groups["index"].Value, System.Globalization.CultureInfo.InvariantCulture)).Distinct().Order().ToList();
	}

	/// <summary>
	/// Gets the pattern of a format placeholder with an optional alignment or format.
	/// </summary>
	/// <returns>The compiled pattern.</returns>
	[GeneratedRegex(@"\{(?<index>\d+)(?:[,:][^}]*)?\}", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
	private static partial Regex PlaceholderPattern();
	#endregion
}
