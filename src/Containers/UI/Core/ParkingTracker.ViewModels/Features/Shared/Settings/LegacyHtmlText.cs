using System.Net;
using System.Text;

namespace ParkingTracker.ViewModels.Features.Shared.Settings;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Turns the HTML fragment that the first version of the app saved as the address of the car (for example
///              <c>&lt;b&gt;Avenue louise 218&lt;/b&gt;</c>, the <c>outerHTML</c> of a heading) into plain text, so that no screen shows markup.
///              It runs where legacy text enters the app and where the saved row is read, because phones that were already migrated hold
///              the markup in their database.
/// </summary>
public static class LegacyHtmlText
{
	#region Public Methods
	/// <summary>
	/// Removes the tags, decodes the entities, trims the text and collapses every run of white space to one space.
	/// </summary>
	/// <param name="text">The saved text, possibly an HTML fragment.</param>
	/// <returns>The plain text; empty when <paramref name="text"/> is <see langword="null"/> or has no text.</returns>
	public static string ToPlainText(string? text)
	{
		if (string.IsNullOrEmpty(text))
		{
			return string.Empty;
		}

		return CollapseWhiteSpace(WebUtility.HtmlDecode(StripTags(text)));
	}
	#endregion

	#region Private Methods
	/// <summary>
	/// Drops everything from a <c>&lt;</c> that starts a tag to its <c>&gt;</c>; a <c>&lt;</c> that is followed by white space or
	/// that never closes is plain text, such as in "a &lt; b".
	/// </summary>
	/// <param name="text">The text with tags.</param>
	/// <returns>The text without tags.</returns>
	private static string StripTags(string text)
	{
		var builder = new StringBuilder(text.Length);
		var index = 0;
		while (index < text.Length)
		{
			var isTagStart = text[index] == '<' && index + 1 < text.Length && !char.IsWhiteSpace(text[index + 1]);
			var close = isTagStart ? text.IndexOf('>', index + 1) : -1;
			if (close < 0)
			{
				builder.Append(text[index]);
				index++;
				continue;
			}

			// A tag separates words ("a<br>b"), so it leaves a space that the collapse then merges.
			builder.Append(' ');
			index = close + 1;
		}

		return builder.ToString();
	}

	/// <summary>
	/// Trims the text and replaces every run of white space with one space.
	/// </summary>
	/// <param name="text">The text.</param>
	/// <returns>The collapsed text.</returns>
	private static string CollapseWhiteSpace(string text)
	{
		var builder = new StringBuilder(text.Length);
		var pendingSpace = false;
		foreach (var character in text)
		{
			if (char.IsWhiteSpace(character))
			{
				pendingSpace = builder.Length > 0;
				continue;
			}

			if (pendingSpace)
			{
				builder.Append(' ');
				pendingSpace = false;
			}

			builder.Append(character);
		}

		return builder.ToString();
	}
	#endregion
}
