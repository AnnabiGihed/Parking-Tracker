using System.Text.RegularExpressions;
using ParkingTracker.Domain.Features.Sectors.ValueObjects.SectorParts;

namespace ParkingTracker.RefreshJobs.Features.CitySectors;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Reads the street table of a City of Brussels sector document from its text with the layout kept (the text that
///              <c>pdftotext -table</c> gives, one string per page, columns kept as runs of spaces). A street starts at the left margin; its
///              Dutch name, an optional postcode and the odd and even house numbers follow in columns whose places are learnt from the rows of
///              the page that have both sides. Lines that do not start at the margin continue the row above. It is the C# port of
///              <c>parse</c> of the former Python builder (<c>build_city_sectors.py</c>, deleted) (ADR-0043 step 11): the same rules, the same results, proven by the tests
///              against the published City sectors.
/// </summary>
public static partial class CityStreetTable
{
	#region Constants
	/// <summary>
	/// The place of the odd column of a page where no row has two sides, in characters from the margin.
	/// </summary>
	private const int DefaultOddColumn = 60;

	/// <summary>
	/// The place of the even column of a page where no row has two sides, in characters from the margin.
	/// </summary>
	private const int DefaultEvenColumn = 90;

	/// <summary>
	/// The number of columns after the names: the odd side and the even side.
	/// </summary>
	private const int SideColumns = 2;
	#endregion

	#region Static Instances
	/// <summary>
	/// The characters that end a line of text.
	/// </summary>
	private static readonly char[] LineBreaks = ['\r', '\n'];
	#endregion

	#region Public Methods
	/// <summary>
	/// Reads the streets of a document.
	/// </summary>
	/// <param name="pages">The text of each page, with the layout kept.</param>
	/// <returns>The streets, in document order; empty when no page holds a street.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="pages"/> is <see langword="null"/>.</exception>
	public static IReadOnlyList<SectorStreet> Parse(IReadOnlyList<string> pages)
	{
		ArgumentNullException.ThrowIfNull(pages);
		var streets = new List<SectorStreet>();
		foreach (var page in pages)
		{
			streets.AddRange(ParsePage(page));
		}

		return streets;
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Reads the streets of one page.
	/// </summary>
	/// <param name="page">The text of the page.</param>
	/// <returns>The streets of the page.</returns>
	private static List<SectorStreet> ParsePage(string page)
	{
		var rows = ReadRows(page);
		var columns = LearnColumns(rows);
		return [.. rows.Select(row => ToStreet(row, columns))];
	}

	/// <summary>
	/// Cuts the lines of a page into rows: a street with its cells, where a line that does not start at the margin adds its cells to
	/// the row above.
	/// </summary>
	/// <param name="page">The text of the page.</param>
	/// <returns>The rows.</returns>
	private static List<StreetRow> ReadRows(string page)
	{
		var rows = new List<StreetRow>();
		foreach (var line in page.Split(LineBreaks).Where(text => text.Trim().Length > 0))
		{
			if (IsHeader(line))
			{
				continue;
			}

			var text = KeepColumns(line);
			var cells = CutCells(text);
			if (cells.Count == 0)
			{
				continue;
			}

			if (text[0] != ' ' && StreetStart().IsMatch(cells[0].Text))
			{
				rows.Add(StreetRow.StartingWith(cells));
			}
			else if (rows.Count > 0)
			{
				rows[^1].Continue(cells);
			}
		}

		return rows;
	}

	/// <summary>
	/// Tells whether a line is a heading, a legend or a footnote of the table.
	/// </summary>
	/// <param name="line">The line.</param>
	/// <returns><see langword="true"/> when the line holds no street.</returns>
	private static bool IsHeader(string line)
	{
		return HeaderLine().IsMatch(line);
	}

	/// <summary>
	/// Rewrites the line so that its cells can be cut by their gaps: the Dutch duplicates after a slash become spaces of the same
	/// length, and a street type followed by a double space becomes one word with the name.
	/// </summary>
	/// <param name="line">The line.</param>
	/// <returns>The line with the same columns.</returns>
	private static string KeepColumns(string line)
	{
		var text = DutchDuplicate().Replace(line, match => new string(' ', match.Length));
		return StreetTypeGap().Replace(text, match => match.Groups["type"].Value + " ");
	}

	/// <summary>
	/// Cuts a line into cells: runs of words that are one space apart, with the place where each cell starts.
	/// </summary>
	/// <param name="text">The line.</param>
	/// <returns>The cells, from left to right.</returns>
	private static List<Cell> CutCells(string text)
	{
		return [.. CellText().Matches(text).Select(match => new Cell(match.Index, match.Value))];
	}

	/// <summary>
	/// Learns where the odd and the even column of a page are: the middle of the places where they start in the rows that have both.
	/// </summary>
	/// <param name="rows">The rows of the page.</param>
	/// <returns>The places of the odd and the even column.</returns>
	private static (int Odd, int Even) LearnColumns(List<StreetRow> rows)
	{
		var complete = rows.Where(row => row.Cells.Count == SideColumns).ToList();
		if (complete.Count == 0)
		{
			return (DefaultOddColumn, DefaultEvenColumn);
		}

		var odd = complete.Select(row => row.Cells[0].Start).Order().ElementAt(complete.Count / 2);
		var even = complete.Select(row => row.Cells[1].Start).Order().ElementAt(complete.Count / 2);
		return (odd, even);
	}

	/// <summary>
	/// Turns a row into a street: each cell goes to the nearer column, then the two sides are cleaned and reconciled.
	/// </summary>
	/// <param name="row">The row.</param>
	/// <param name="columns">The places of the odd and the even column.</param>
	/// <returns>The street.</returns>
	private static SectorStreet ToStreet(StreetRow row, (int Odd, int Even) columns)
	{
		var odd = new List<string>();
		var even = new List<string>();
		foreach (var cell in row.Cells.Where(cell => !string.Equals(cell.Text, "/", StringComparison.Ordinal)))
		{
			var nearerToOdd = Math.Abs(cell.Start - columns.Odd) <= Math.Abs(cell.Start - columns.Even);
			(nearerToOdd ? odd : even).Add(cell.Text);
		}

		var (oddRule, evenRule) = Reconcile(CitySideRule.Clean(string.Join(' ', odd)), CitySideRule.Clean(string.Join(' ', even)));
		return new SectorStreet(row.FrenchName, row.DutchName ?? row.FrenchName, oddRule, evenRule, row.Postcode, EmptyMeansWholeSide: true);
	}

	/// <summary>
	/// Reconciles the two sides of a street. A condition in words on one side makes an empty other side unreliable (empty would mean
	/// the whole side), so both sides ask to check the signs; a list of three or more numbers mixes odd and even numbers (squares) and
	/// applies to both sides.
	/// </summary>
	/// <param name="odd">The cleaned odd side.</param>
	/// <param name="even">The cleaned even side.</param>
	/// <returns>The two sides, odd first.</returns>
	private static (string Odd, string Even) Reconcile(string odd, string even)
	{
		if (CitySideRule.IsCheck(odd) && even.Length == 0)
		{
			even = odd;
		}
		else if (CitySideRule.IsCheck(even) && odd.Length == 0)
		{
			odd = even;
		}

		// Both values are read before either side is replaced, as the Python builder does, so a list on the even side still wins.
		foreach (var side in new[] { odd, even }.Where(CitySideRule.IsMixedList))
		{
			(odd, even) = (side, side);
		}

		return (odd, even);
	}

	/// <summary>
	/// Matches the lines that are headings, legends or footnotes.
	/// </summary>
	/// <returns>The regular expression.</returns>
	[GeneratedRegex(@"Noms des rues|Straatnaam|Numéros|nummers van|UNIQUEMENT|^\s*\*|ALLEEN TUSSEN", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
	private static partial Regex HeaderLine();

	/// <summary>
	/// Matches the Dutch words that the document repeats after a slash.
	/// </summary>
	/// <returns>The regular expression.</returns>
	[GeneratedRegex(@"/\s*(tot\s+einde|buiten\s+zone)", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
	private static partial Regex DutchDuplicate();

	/// <summary>
	/// Matches a street type that is followed by a double space inside the name of the street.
	/// </summary>
	/// <returns>The regular expression.</returns>
	[GeneratedRegex(@"^(?<type>Rue|Avenue|Place|Boulevard|Chaussée|Square|Quai|Impasse|Allée|Parvis|Cité|Drève|Chemin)  +(?=\S)", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
	private static partial Regex StreetTypeGap();

	/// <summary>
	/// Matches a cell: words separated by one space.
	/// </summary>
	/// <returns>The regular expression.</returns>
	[GeneratedRegex(@"\S+(?: \S+)*", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
	private static partial Regex CellText();

	/// <summary>
	/// Matches the first letter of a street name.
	/// </summary>
	/// <returns>The regular expression.</returns>
	[GeneratedRegex(@"^[A-ZÀ-Ý]", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
	private static partial Regex StreetStart();

	/// <summary>
	/// Matches a postcode, or two joined by a plus sign.
	/// </summary>
	/// <returns>The regular expression.</returns>
	[GeneratedRegex(@"^\d{4}(\+\d{4})?$", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
	private static partial Regex PostcodeCell();
	#endregion

	#region Nested Types
	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : One cell of a line of the table: its text and the place where it starts, in characters from the left of the page.
	/// </summary>
	/// <param name="Start">The place where the cell starts.</param>
	/// <param name="Text">The text of the cell.</param>
	private sealed record Cell(int Start, string Text);

	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : One street of the table while the page is read: its names, its postcode and the cells after them, which later lines
	///              of the same row can add to.
	/// </summary>
	private sealed class StreetRow
	{
		#region Constructors
		/// <summary>
		/// Initializes a new instance of the <see cref="StreetRow"/> class.
		/// </summary>
		/// <param name="frenchName">The French name of the street.</param>
		/// <param name="postcode">The postcode, or <see langword="null"/>.</param>
		/// <param name="dutchName">The Dutch name, or <see langword="null"/> when the line has no more cells.</param>
		/// <param name="cells">The cells after the names.</param>
		private StreetRow(string frenchName, string? postcode, string? dutchName, List<Cell> cells)
		{
			FrenchName = frenchName;
			Postcode = postcode;
			DutchName = dutchName;
			Cells = cells;
		}
		#endregion

		#region Properties
		/// <summary>
		/// Gets the French name of the street.
		/// </summary>
		public string FrenchName { get; }

		/// <summary>
		/// Gets the postcode, or <see langword="null"/>.
		/// </summary>
		public string? Postcode { get; }

		/// <summary>
		/// Gets the Dutch name, or <see langword="null"/> when the line has none.
		/// </summary>
		public string? DutchName { get; }

		/// <summary>
		/// Gets the cells after the names, which later lines of the row can add to.
		/// </summary>
		public List<Cell> Cells { get; }
		#endregion

		#region Factory Methods
		/// <summary>
		/// Starts a row from the cells of the line that holds the street name.
		/// </summary>
		/// <param name="cells">The cells of the line, the first being the French name.</param>
		/// <returns>The row.</returns>
		public static StreetRow StartingWith(List<Cell> cells)
		{
			var rest = cells.Skip(1).ToList();
			string? postcode = null;
			if (rest.Count > 0 && PostcodeCell().IsMatch(rest[0].Text))
			{
				postcode = rest[0].Text;
				rest.RemoveAt(0);
			}

			return rest.Count == 0
				? new StreetRow(cells[0].Text, postcode, null, [])
				: new StreetRow(cells[0].Text, postcode, rest[0].Text, [.. rest.Skip(1)]);
		}
		#endregion

		#region Public Methods
		/// <summary>
		/// Adds the cells of a line that continues this row.
		/// </summary>
		/// <param name="more">The cells of the line.</param>
		public void Continue(List<Cell> more)
		{
			Cells.AddRange(more);
		}
		#endregion
	}
	#endregion
}
