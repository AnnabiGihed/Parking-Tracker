using System.Globalization;
using System.Text;

namespace ParkingTracker.Domain.Features.VehicleCatalogue.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Folds the spellings of a make or model into one comparable key, so that "Škoda", "SKODA" and "skoda" meet and
///              "ID.3" and "ID 3" meet in the compact form (ADR-0042). The key is for matching only; the display name is a
///              spelling taken from the source.
/// </summary>
public static class VehicleTextKey
{
	#region Static Instances
	/// <summary>
	/// The letters that Unicode decomposition leaves alone and that the sources write in their plain forms, by upper-case folding.
	/// </summary>
	private static readonly Dictionary<int, string> LetterFolds = new()
	{
		['ß'] = "SS",
		['ẞ'] = "SS",
		['Æ'] = "AE",
		['æ'] = "AE",
		['Œ'] = "OE",
		['œ'] = "OE",
		['Ø'] = "O",
		['ø'] = "O",
		['Đ'] = "D",
		['đ'] = "D",
		['Ł'] = "L",
		['ł'] = "L",
		['Þ'] = "TH",
		['þ'] = "TH",
		['ı'] = "I",
	};
	#endregion

	#region Public Methods
	/// <summary>
	/// Builds the text key: decomposed (NFKD), without diacritics, with the letters of <see cref="LetterFolds"/> folded (for
	/// example <c>ß</c> to <c>SS</c>), in upper case of the invariant culture, with every run of characters that are neither
	/// letters nor digits replaced by one space, and trimmed. Text is read by code point, so a letter outside the basic plane
	/// is kept and a broken surrogate counts as a separator.
	/// </summary>
	/// <param name="text">The raw text, or <see langword="null"/>.</param>
	/// <returns>The key; empty when the text is missing or holds no letter or digit.</returns>
	public static string Create(string? text)
	{
		if (string.IsNullOrWhiteSpace(text))
		{
			return string.Empty;
		}

		var valid = new StringBuilder(text.Length);
		foreach (var rune in text.EnumerateRunes())
		{
			_ = valid.Append(rune.ToString());
		}

		var key = new StringBuilder(text.Length);
		var pendingSeparator = false;
		foreach (var rune in valid.ToString().Normalize(NormalizationForm.FormKD).EnumerateRunes())
		{
			if (Rune.GetUnicodeCategory(rune) == UnicodeCategory.NonSpacingMark)
			{
				continue;
			}

			if (!Rune.IsLetterOrDigit(rune))
			{
				pendingSeparator = key.Length > 0;
				continue;
			}

			if (pendingSeparator)
			{
				_ = key.Append(' ');
				pendingSeparator = false;
			}

			_ = LetterFolds.TryGetValue(rune.Value, out var folded)
				? key.Append(folded)
				: key.Append(Rune.ToUpperInvariant(rune).ToString());
		}

		return key.ToString();
	}

	/// <summary>
	/// Builds the compact key: the text key without spaces.
	/// </summary>
	/// <param name="text">The raw text, or <see langword="null"/>.</param>
	/// <returns>The compact key; empty when the text holds no letter or digit.</returns>
	public static string Compact(string? text) => Create(text).Replace(" ", string.Empty, StringComparison.Ordinal);
	#endregion
}
