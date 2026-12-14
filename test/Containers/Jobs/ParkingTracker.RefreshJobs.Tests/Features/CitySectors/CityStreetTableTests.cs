using ParkingTracker.RefreshJobs.Features.CitySectors;

namespace ParkingTracker.RefreshJobs.Tests.Features.CitySectors;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests of <see cref="CityStreetTable"/> and <see cref="CityPdfText"/> on small inputs (ADR-0043 step 11): the rules of
///              the table one by one (headings skipped, columns learnt from the rows with two sides, postcodes, continuation lines, mixed
///              lists), and the refusal of bytes that are not a PDF. The ten recorded documents are covered by the parity tests.
/// </summary>
public sealed class CityStreetTableTests
{
	#region Table Tests
	/// <summary>
	/// Verifies a page with a heading, a street with both sides, a street with one side outside the sector, a street without numbers and a
	/// footnote: the heading and the footnote are skipped and each cell goes to its column.
	/// </summary>
	[Fact]
	public void Parse_AShortPage_ShouldReadTheStreetsAndSkipTheHeadings()
	{
		var page = string.Join('\n',
			"Noms des rues FR           Straatnaam NL               Numéros impairs",
			"Avenue Legrand             Legrandlaan                 1-25                      2-22",
			"Avenue du Congo            Kongolaan                   7-15                      hors / buiten zone",
			"Avenue Lloyd George        Lloyd Georgelaan",
			"* sous réserve de modification");

		var streets = CityStreetTable.Parse([page]);

		streets.Select(street => (street.FrenchName, street.DutchName, street.Odd, street.Even)).Should().Equal(
			("Avenue Legrand", "Legrandlaan", "1-25", "2-22"),
			("Avenue du Congo", "Kongolaan", "7-15", "hors"),
			("Avenue Lloyd George", "Lloyd Georgelaan", string.Empty, string.Empty));
		streets.Should().OnlyContain(street => street.EmptyMeansWholeSide && street.Postcode == null);
	}

	/// <summary>
	/// Verifies that a postcode between the names and the numbers is kept and not read as a side.
	/// </summary>
	[Fact]
	public void Parse_AStreetWithAPostcode_ShouldKeepThePostcode()
	{
		var page = "Rue Blanche   1020   Blanchestraat      1-13        2-12";

		var streets = CityStreetTable.Parse([page]);

		streets.Should().ContainSingle().Which.Postcode.Should().Be("1020");
		streets[0].Odd.Should().Be("1-13");
		streets[0].Even.Should().Be("2-12");
	}

	/// <summary>
	/// Verifies that a line that does not start at the margin adds its cells to the street above.
	/// </summary>
	[Fact]
	public void Parse_AWrappedLine_ShouldContinueTheStreetAbove()
	{
		var page = string.Join('\n',
			"Rue Haute                  Hoogstraat                  1-13                      2-12",
			"Avenue Louise              Louizalaan                  59 à fin",
			"                                                                                 54 à fin");

		var streets = CityStreetTable.Parse([page]);

		streets.Select(street => (street.Odd, street.Even)).Should().Equal(("1-13", "2-12"), ("59 à fin", "54 à fin"));
	}

	/// <summary>
	/// Verifies that a condition in words on one side is asked of both sides, and that a list of three numbers applies to both sides.
	/// </summary>
	[Fact]
	public void Parse_AConditionAndAMixedList_ShouldApplyToBothSides()
	{
		var page = string.Join('\n',
			"Avenue Haute               Hoogstraat                  côté parc",
			"Square Haut                Hoogsquare                  7, 8, 9 & 10");

		var streets = CityStreetTable.Parse([page]);

		streets.Select(street => (street.Odd, street.Even)).Should().Equal(("check: côté parc", "check: côté parc"), ("7 et 8 et 9 et 10", "7 et 8 et 9 et 10"));
	}

	/// <summary>
	/// Verifies that a page without a street gives none, and that a missing list of pages is refused.
	/// </summary>
	[Fact]
	public void Parse_WithoutStreets_ShouldBeEmpty()
	{
		CityStreetTable.Parse(["", "Noms des rues FR   Straatnaam NL"]).Should().BeEmpty();
		var parse = () => CityStreetTable.Parse(null!);
		parse.Should().Throw<ArgumentNullException>();
	}
	#endregion

	#region Document Tests
	/// <summary>
	/// Verifies that bytes that are not a PDF are refused with the exception of the builder, not the one of the library.
	/// </summary>
	[Fact]
	public void Read_BytesThatAreNotAPdf_ShouldThrowInvalidData()
	{
		var read = () => CityPdfText.Read("%PDF-1.7 not a document"u8.ToArray());

		read.Should().Throw<InvalidDataException>();
	}

	/// <summary>
	/// Verifies that a document cut after its first bytes is refused with the exception of the builder, whatever the library throws on it.
	/// </summary>
	[Fact]
	public void Read_ACutDocument_ShouldThrowInvalidData()
	{
		var whole = RecordedCityDocuments.Read("https://www.bruxelles.be/sites/default/files/bxl/LOUISE.pdf");

		var read = () => CityPdfText.Read(whole[..64]);

		read.Should().Throw<InvalidDataException>();
	}

	/// <summary>
	/// Verifies that a recorded document gives one text per page with its first street at the left margin.
	/// </summary>
	[Fact]
	public void Read_ARecordedDocument_ShouldKeepTheStreetsAtTheLeftMargin()
	{
		var pages = CityPdfText.Read(RecordedCityDocuments.Read("https://www.bruxelles.be/sites/default/files/bxl/LOUISE.pdf"));

		pages.Should().NotBeEmpty();
		pages[0].Split('\n').Should().Contain(line => line.StartsWith("Avenue Legrand", StringComparison.Ordinal) && line.Contains("Legrandlaan", StringComparison.Ordinal));
	}
	#endregion
}
