namespace ParkingTracker.Architecture.Tests.Scanning;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Finds user texts written as quoted strings of two or more words in one of our own scripts under <c>wwwroot/js</c> (ADR-0044, section 7). Comments are skipped; the vendored libraries are left out by the folder scanner, not here.
/// </summary>
public static class ScriptTextScanner
{
	#region Public Methods
	/// <summary>
	/// Scans the source of a script file.
	/// </summary>
	/// <param name="source">The text of the file.</param>
	/// <param name="path">The path to report in the findings.</param>
	/// <returns>The user texts found, in order of appearance.</returns>
	public static IReadOnlyList<UserTextFinding> Scan(string source, string path)
	{
		var normalized = source.Replace("\r\n", "\n", StringComparison.Ordinal);
		var lines = normalized.Split('\n');
		var findings = new List<UserTextFinding>();
		var line = 1;
		var index = 0;

		while (index < normalized.Length)
		{
			var character = normalized[index];
			if (character == '\n')
			{
				line++;
				index++;
			}
			else if (character == '/' && Next(normalized, index) == '/')
			{
				index = SkipLineComment(normalized, index);
			}
			else if (character == '/' && Next(normalized, index) == '*')
			{
				var end = SkipBlockComment(normalized, index);
				line += normalized.AsSpan(index, end - index).Count('\n');
				index = end;
			}
			else if (character is '"' or '\'' or '`')
			{
				var end = SkipString(normalized, index);
				AddFinding(normalized.Substring(index + 1, Math.Max(0, end - index - 2)), line, lines, path, findings);
				line += normalized.AsSpan(index, end - index).Count('\n');
				index = end;
			}
			else
			{
				index++;
			}
		}

		return findings;
	}
	#endregion

	#region Private Methods
	/// <summary>
	/// Reads the character after the one at the index.
	/// </summary>
	/// <param name="text">The text.</param>
	/// <param name="index">The index of the current character.</param>
	/// <returns>The next character, or <c>\0</c> at the end.</returns>
	private static char Next(string text, int index)
	{
		return index + 1 < text.Length ? text[index + 1] : '\0';
	}

	/// <summary>
	/// Finds the end of a line comment.
	/// </summary>
	/// <param name="text">The text.</param>
	/// <param name="start">The index of the first slash.</param>
	/// <returns>The index of the line break, or the end of the text.</returns>
	private static int SkipLineComment(string text, int start)
	{
		var end = text.IndexOf('\n', start);
		return end < 0 ? text.Length : end;
	}

	/// <summary>
	/// Finds the end of a block comment.
	/// </summary>
	/// <param name="text">The text.</param>
	/// <param name="start">The index of the opening slash.</param>
	/// <returns>The index after the closing marker, or the end of the text.</returns>
	private static int SkipBlockComment(string text, int start)
	{
		var end = text.IndexOf("*/", start + 2, StringComparison.Ordinal);
		return end < 0 ? text.Length : end + 2;
	}

	/// <summary>
	/// Finds the end of a quoted string, honouring backslash escapes; a plain quote ends at the line break.
	/// </summary>
	/// <param name="text">The text.</param>
	/// <param name="start">The index of the opening quote.</param>
	/// <returns>The index after the closing quote.</returns>
	private static int SkipString(string text, int start)
	{
		var quote = text[start];
		var index = start + 1;
		while (index < text.Length && text[index] != quote && (text[index] != '\n' || quote == '`'))
		{
			index += text[index] == '\\' ? 2 : 1;
		}

		return Math.Min(index + 1, text.Length);
	}

	/// <summary>
	/// Adds a finding when the text reads as two or more words and its line is not marked.
	/// </summary>
	/// <param name="text">The text inside the quotes.</param>
	/// <param name="line">The 1-based line where the string starts.</param>
	/// <param name="lines">The lines of the file.</param>
	/// <param name="path">The path to report.</param>
	/// <param name="findings">The findings to add to.</param>
	private static void AddFinding(string text, int line, string[] lines, string path, List<UserTextFinding> findings)
	{
		if (TextHeuristics.HasTwoWords(text) && !TextHeuristics.IsMarked(lines[line - 1]))
		{
			findings.Add(new UserTextFinding(path, line, text, "two-words"));
		}
	}
	#endregion
}
