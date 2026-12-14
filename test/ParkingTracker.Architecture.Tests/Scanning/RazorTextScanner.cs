using System.Text;
using System.Text.RegularExpressions;

namespace ParkingTracker.Architecture.Tests.Scanning;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Finds user texts written in a Razor file (ADR-0044, section 7): any letter in the text between tags, and any letter in the value of a user-visible attribute (<c>title</c>, <c>placeholder</c>, <c>alt</c>, <c>aria-label</c>, and the Radzen parameters <c>Text</c>, <c>Title</c>, <c>Placeholder</c>, <c>EmptyText</c>). Code blocks, Razor comments, directives and <c>@</c> expressions are removed first.
/// </summary>
public static partial class RazorTextScanner
{
	#region Static Instances
	/// <summary>
	/// The Razor keywords that open a code construct with a parenthesized head and a braced body.
	/// </summary>
	private static readonly string[] ControlKeywords = ["if", "foreach", "for", "while", "switch", "lock", "using"];

	/// <summary>
	/// The character that separates two pieces of text in the stripped markup.
	/// </summary>
	private const char Separator = '\u0001';
	#endregion

	#region Public Methods
	/// <summary>
	/// Scans the source of a Razor file.
	/// </summary>
	/// <param name="source">The text of the file.</param>
	/// <param name="path">The path to report in the findings.</param>
	/// <returns>The user texts found, in order of appearance.</returns>
	public static IReadOnlyList<UserTextFinding> Scan(string source, string path)
	{
		var normalized = source.Replace("\r\n", "\n", StringComparison.Ordinal);
		var lines = normalized.Split('\n');
		var markup = StripCodeAndComments(normalized);
		var findings = new List<UserTextFinding>();

		var withoutTags = TagPattern().Replace(markup, tag => ReadTag(tag, lines, path, findings));
		AddTextFindings(withoutTags, lines, path, findings);

		return findings.OrderBy(finding => finding.Line).ToList();
	}
	#endregion

	#region Private Methods
	/// <summary>
	/// Removes comments, directives, code blocks, script and style content and <c>@</c> expressions, keeping the line breaks so that positions stay true.
	/// </summary>
	/// <param name="source">The text of the file, with <c>\n</c> line breaks.</param>
	/// <returns>The markup that remains.</returns>
	private static string StripCodeAndComments(string source)
	{
		var text = Blank(source, RazorCommentPattern());
		text = Blank(text, HtmlCommentPattern());
		text = Blank(text, ScriptAndStylePattern());
		text = Blank(text, DirectivePattern());
		text = RemoveCodeConstructs(text);
		text = Blank(text, ElsePattern());
		text = Blank(text, EntityPattern());
		return text;
	}

	/// <summary>
	/// Replaces every match with the line breaks it holds, so the text around it keeps its line.
	/// </summary>
	/// <param name="text">The text to clean.</param>
	/// <param name="pattern">The pattern of what to remove.</param>
	/// <returns>The cleaned text.</returns>
	private static string Blank(string text, Regex pattern)
	{
		return pattern.Replace(text, match => new string('\n', match.Value.Count(character => character == '\n')));
	}

	/// <summary>
	/// Removes <c>@code</c>, <c>@functions</c> and <c>@{ }</c> blocks, the head of <c>@if (...)</c> style constructs, and <c>@</c> expressions.
	/// </summary>
	/// <param name="text">The text to clean.</param>
	/// <returns>The text without code.</returns>
	private static string RemoveCodeConstructs(string text)
	{
		var result = new StringBuilder(text.Length);
		var index = 0;

		while (index < text.Length)
		{
			if (text[index] != '@' || index + 1 >= text.Length)
			{
				result.Append(text[index]);
				index++;
				continue;
			}

			var end = FindCodeEnd(text, index);
			result.Append('\n', text.AsSpan(index, end - index).Count('\n'));
			index = end;
		}

		return result.ToString();
	}

	/// <summary>
	/// Finds where the code that starts with an <c>@</c> at the given index ends.
	/// </summary>
	/// <param name="text">The text.</param>
	/// <param name="start">The index of the <c>@</c>.</param>
	/// <returns>The index after the code construct.</returns>
	private static int FindCodeEnd(string text, int start)
	{
		var next = text[start + 1];
		if (next == '@')
		{
			return start + 2;
		}

		if (next is '(' or '{')
		{
			return SkipBalanced(text, start + 1);
		}

		var word = IdentifierPattern().Match(text, start + 1);
		if (!word.Success || word.Index != start + 1)
		{
			return start + 1;
		}

		var position = start + 1 + word.Length;
		if (word.Value is "code" or "functions")
		{
			return SkipBalanced(text, SkipWhitespace(text, position));
		}

		if (ControlKeywords.Contains(word.Value, StringComparer.Ordinal))
		{
			var afterHead = SkipBalanced(text, SkipWhitespace(text, position));
			var body = SkipWhitespace(text, afterHead);
			return body < text.Length && text[body] == '{' ? body + 1 : afterHead;
		}

		return SkipImplicitExpression(text, position);
	}

	/// <summary>
	/// Skips an implicit Razor expression: member accesses, calls and indexers that follow an identifier.
	/// </summary>
	/// <param name="text">The text.</param>
	/// <param name="position">The index after the first identifier.</param>
	/// <returns>The index after the expression.</returns>
	private static int SkipImplicitExpression(string text, int position)
	{
		var current = position;
		while (current < text.Length)
		{
			if (text[current] is '(' or '[')
			{
				current = SkipBalanced(text, current);
			}
			else if (text[current] == '.' && current + 1 < text.Length && char.IsLetter(text[current + 1]))
			{
				current += 1 + IdentifierPattern().Match(text, current + 1).Length;
			}
			else
			{
				break;
			}
		}

		return current;
	}

	/// <summary>
	/// Skips a balanced group of parentheses, brackets or braces that starts at the index, ignoring brackets inside string literals.
	/// </summary>
	/// <param name="text">The text.</param>
	/// <param name="start">The index of the opening bracket; any other character skips nothing.</param>
	/// <returns>The index after the closing bracket, or the end of the text when it is not closed.</returns>
	private static int SkipBalanced(string text, int start)
	{
		if (start >= text.Length || text[start] is not ('(' or '[' or '{'))
		{
			return start;
		}

		var depth = 0;
		var quote = '\0';
		for (var index = start; index < text.Length; index++)
		{
			var character = text[index];
			if (quote != '\0')
			{
				quote = UpdateQuote(text, ref index, quote);
			}
			else if (character is '"' or '\'')
			{
				quote = character;
			}
			else if (character is '(' or '[' or '{')
			{
				depth++;
			}
			else if (character is ')' or ']' or '}')
			{
				depth--;
				if (depth == 0)
				{
					return index + 1;
				}
			}
		}

		return text.Length;
	}

	/// <summary>
	/// Moves through a quoted literal: an escaped character is skipped and the closing quote ends the literal.
	/// </summary>
	/// <param name="text">The text.</param>
	/// <param name="index">The current index; moved past an escaped character.</param>
	/// <param name="quote">The quote that opened the literal.</param>
	/// <returns>The quote still open, or <c>\0</c> when the literal ended.</returns>
	private static char UpdateQuote(string text, ref int index, char quote)
	{
		if (text[index] == '\\')
		{
			index++;
			return quote;
		}

		return text[index] == quote ? '\0' : quote;
	}

	/// <summary>
	/// Skips spaces, tabs and line breaks.
	/// </summary>
	/// <param name="text">The text.</param>
	/// <param name="position">The index to start from.</param>
	/// <returns>The index of the next other character.</returns>
	private static int SkipWhitespace(string text, int position)
	{
		var current = position;
		while (current < text.Length && char.IsWhiteSpace(text[current]))
		{
			current++;
		}

		return current;
	}

	/// <summary>
	/// Reads the user-visible attributes of a tag and replaces the tag by a separator.
	/// </summary>
	/// <param name="tag">The tag match.</param>
	/// <param name="lines">The lines of the file.</param>
	/// <param name="path">The path to report.</param>
	/// <param name="findings">The findings to add to.</param>
	/// <returns>A separator followed by the line breaks of the tag.</returns>
	private static string ReadTag(Match tag, string[] lines, string path, List<UserTextFinding> findings)
	{
		foreach (Match attribute in VisibleAttributePattern().Matches(tag.Value))
		{
			var value = attribute.Groups["value"].Value;
			var line = LineOf(tag, attribute.Index);
			if (TextHeuristics.HasLetterAndIsNotTechnical(value) && !TextHeuristics.IsMarked(lines[Math.Min(line, lines.Length) - 1]))
			{
				findings.Add(new UserTextFinding(path, line, value, "visible-attribute"));
			}
		}

		return Separator + new string('\n', tag.Value.Count(character => character == '\n'));
	}

	/// <summary>
	/// Works out the 1-based line of an attribute from the position of its tag in the markup.
	/// </summary>
	/// <param name="tag">The tag match.</param>
	/// <param name="attributeIndex">The index of the attribute inside the tag text.</param>
	/// <returns>The 1-based line.</returns>
	private static int LineOf(Match tag, int attributeIndex)
	{
		var linesBeforeTag = tag.Result("$`").Count(character => character == '\n');
		var linesInsideTag = tag.Value.AsSpan(0, attributeIndex).Count('\n');
		return linesBeforeTag + linesInsideTag + 1;
	}

	/// <summary>
	/// Adds a finding for every piece of text between tags that holds a letter.
	/// </summary>
	/// <param name="markup">The markup with tags replaced by separators.</param>
	/// <param name="lines">The lines of the file.</param>
	/// <param name="path">The path to report.</param>
	/// <param name="findings">The findings to add to.</param>
	private static void AddTextFindings(string markup, string[] lines, string path, List<UserTextFinding> findings)
	{
		var line = 1;
		foreach (var piece in markup.Split(Separator))
		{
			var firstLetter = piece.FirstOrDefault(char.IsLetter);
			if (firstLetter != '\0')
			{
				var letterLine = line + piece.AsSpan(0, piece.IndexOf(firstLetter, StringComparison.Ordinal)).Count('\n');
				if (!TextHeuristics.IsMarked(lines[Math.Min(letterLine, lines.Length) - 1]))
				{
					findings.Add(new UserTextFinding(path, letterLine, piece.Trim(), "markup-text"));
				}
			}

			line += piece.Count(character => character == '\n');
		}
	}

	/// <summary>
	/// Gets the pattern of a Razor comment.
	/// </summary>
	/// <returns>The compiled pattern.</returns>
	[GeneratedRegex(@"@\*.*?\*@", RegexOptions.Singleline | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
	private static partial Regex RazorCommentPattern();

	/// <summary>
	/// Gets the pattern of an HTML comment.
	/// </summary>
	/// <returns>The compiled pattern.</returns>
	[GeneratedRegex(@"<!--.*?-->", RegexOptions.Singleline | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
	private static partial Regex HtmlCommentPattern();

	/// <summary>
	/// Gets the pattern of a <c>script</c> or <c>style</c> element with its content.
	/// </summary>
	/// <returns>The compiled pattern.</returns>
	[GeneratedRegex(@"<(?<tag>script|style)\b.*?</\k<tag>\s*>", RegexOptions.Singleline | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
	private static partial Regex ScriptAndStylePattern();

	/// <summary>
	/// Gets the pattern of a Razor directive line such as <c>@page "/car"</c> or <c>@inject X y</c>.
	/// </summary>
	/// <returns>The compiled pattern.</returns>
	[GeneratedRegex(@"^[ \t]*@(?:page|using|inject|inherits|implements|namespace|attribute|typeparam|rendermode|layout|preservewhitespace)\b[^\n]*", RegexOptions.Multiline | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
	private static partial Regex DirectivePattern();

	/// <summary>
	/// Gets the pattern of an <c>else</c> that follows a closing brace.
	/// </summary>
	/// <returns>The compiled pattern.</returns>
	[GeneratedRegex(@"\}\s*else(?:\s+if\s*\([^)]*\))?", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
	private static partial Regex ElsePattern();

	/// <summary>
	/// Gets the pattern of an HTML entity such as <c>&amp;nbsp;</c>.
	/// </summary>
	/// <returns>The compiled pattern.</returns>
	[GeneratedRegex(@"&#?\w+;", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
	private static partial Regex EntityPattern();

	/// <summary>
	/// Gets the pattern of an identifier.
	/// </summary>
	/// <returns>The compiled pattern.</returns>
	[GeneratedRegex(@"[A-Za-z_]\w*", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
	private static partial Regex IdentifierPattern();

	/// <summary>
	/// Gets the pattern of a tag, which may hold quoted values that contain a greater-than sign.
	/// </summary>
	/// <returns>The compiled pattern.</returns>
	[GeneratedRegex(@"<[A-Za-z/!][^>""']*(?:(?:""[^""]*""|'[^']*')[^>""']*)*>", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
	private static partial Regex TagPattern();

	/// <summary>
	/// Gets the pattern of a user-visible attribute with a quoted value.
	/// </summary>
	/// <returns>The compiled pattern.</returns>
	[GeneratedRegex(@"(?<![\w:-])(?:title|placeholder|alt|aria-label|Text|Title|Placeholder|EmptyText)\s*=\s*""(?<value>[^""]*)""", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
	private static partial Regex VisibleAttributePattern();
	#endregion
}
