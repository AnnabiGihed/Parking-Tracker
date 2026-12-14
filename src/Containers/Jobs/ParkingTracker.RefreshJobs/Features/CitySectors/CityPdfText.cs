using System.Text;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;

namespace ParkingTracker.RefreshJobs.Features.CitySectors;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Reads the text of a City of Brussels sector document in managed code and keeps its layout, as <c>pdftotext -table</c> does
///              for the Python builder: one string per page, the words of one line on one text line, and the gaps between the columns as
///              runs of spaces in proportion to the distance on the page. The jobs image is chiseled and has no command line tools, so the
///              text cannot come from an external program. Only the layout that <see cref="CityStreetTable"/> relies on is reproduced: the
///              left margin at the first character, a single space inside a cell, at least two spaces between cells, and the columns where
///              they were.
/// </summary>
public static class CityPdfText
{
	#region Constants
	/// <summary>
	/// The largest distance between the baselines of two words that still lie on one line, as a share of the height of the text.
	/// </summary>
	private const double SameLineShare = 0.5;

	/// <summary>
	/// The widest gap between two words of one cell, as a share of the height of the text; a wider gap starts a new cell.
	/// </summary>
	private const double CellGapShare = 0.9;

	/// <summary>
	/// The fewest spaces between two cells, so that a cell is never glued to the next.
	/// </summary>
	private const int MinimumCellSeparation = 2;
	#endregion

	#region Public Methods
	/// <summary>
	/// Reads the text of each page of a document.
	/// </summary>
	/// <param name="document">The bytes of the PDF.</param>
	/// <returns>The text of each page, with the layout kept; a page without text is an empty string.</returns>
	/// <exception cref="InvalidDataException">The bytes are not a PDF that can be read.</exception>
	public static IReadOnlyList<string> Read(byte[] document)
	{
		ArgumentNullException.ThrowIfNull(document);
		try
		{
			using var pdf = PdfDocument.Open(document);
			return [.. pdf.GetPages().Select(ReadPage)];
		}
		catch (Exception exception) when (exception is not (OperationCanceledException or OutOfMemoryException))
		{
			// A damaged file makes PdfPig throw more than its own types (index, overflow, format); none of them is a failure of this host.
			throw new InvalidDataException("The City document cannot be read as a PDF.", exception);
		}
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Reads one page.
	/// </summary>
	/// <param name="page">The page.</param>
	/// <returns>The text of the page, one line per text line.</returns>
	private static string ReadPage(Page page)
	{
		var words = page.GetWords().Where(word => word.Text.Trim().Length > 0).ToList();
		if (words.Count == 0)
		{
			return string.Empty;
		}

		var margin = words.Min(word => word.BoundingBox.Left);
		var characterWidth = CharacterWidth(words);
		var text = new StringBuilder();
		foreach (var line in Lines(words))
		{
			text.Append(Layout(line, margin, characterWidth)).Append('\n');
		}

		return text.ToString();
	}

	/// <summary>
	/// Measures the width of one character of the page: the median of the widths of the letters, so a column at a given distance from
	/// the margin lands at the same character in every line.
	/// </summary>
	/// <param name="words">The words of the page.</param>
	/// <returns>The width of a character, in points.</returns>
	private static double CharacterWidth(List<Word> words)
	{
		var widths = words.SelectMany(word => word.Letters).Select(letter => letter.Width).Where(width => width > 0).Order().ToList();
		return widths[widths.Count / 2];
	}

	/// <summary>
	/// Groups the words into lines, from the top of the page to the bottom and, in a line, from left to right.
	/// </summary>
	/// <param name="words">The words of the page.</param>
	/// <returns>The lines.</returns>
	private static List<List<Word>> Lines(List<Word> words)
	{
		var lines = new List<List<Word>>();
		var lineBaseline = 0.0;
		foreach (var word in words.OrderByDescending(Baseline).ThenBy(word => word.BoundingBox.Left))
		{
			var tolerance = word.BoundingBox.Height * SameLineShare;
			if (lines.Count == 0 || lineBaseline - Baseline(word) > tolerance)
			{
				lines.Add([]);
				lineBaseline = Baseline(word);
			}

			lines[^1].Add(word);
		}

		return [.. lines.Select(line => line.OrderBy(word => word.BoundingBox.Left).ToList())];
	}

	/// <summary>
	/// Gets the height of the baseline of a word on the page.
	/// </summary>
	/// <param name="word">The word.</param>
	/// <returns>The vertical place of the baseline, in points from the bottom of the page.</returns>
	private static double Baseline(Word word)
	{
		return word.Letters[0].StartBaseLine.Y;
	}

	/// <summary>
	/// Writes one line: words close together are one cell, one space apart; a wider gap starts a new cell at the column the word has on
	/// the page, never nearer than two spaces to the previous cell.
	/// </summary>
	/// <param name="line">The words of the line, from left to right.</param>
	/// <param name="margin">The left edge of the text of the page, in points.</param>
	/// <param name="characterWidth">The width of one character, in points.</param>
	/// <returns>The text of the line.</returns>
	private static string Layout(List<Word> line, double margin, double characterWidth)
	{
		var text = new StringBuilder();
		Word? previous = null;
		foreach (var word in line)
		{
			var column = (int)Math.Round((word.BoundingBox.Left - margin) / characterWidth);
			if (previous is null)
			{
				text.Append(' ', column);
			}
			else if (word.BoundingBox.Left - previous.BoundingBox.Right <= word.BoundingBox.Height * CellGapShare)
			{
				text.Append(' ');
			}
			else
			{
				text.Append(' ', Math.Max(MinimumCellSeparation, column - text.Length));
			}

			text.Append(word.Text);
			previous = word;
		}

		return text.ToString();
	}
	#endregion
}
