using ParkingTracker.Domain.Features.Sectors.ValueObjects.SectorParts;
using ParkingTracker.RefreshJobs.Features.CitySectors;

namespace ParkingTracker.RefreshJobs.Tests.Features.CitySectors;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Proves the C# builder against the Python builder it replaces (ADR-0043 step 11): the ten recorded City documents, read by
///              <see cref="CityPdfText"/> and parsed by <see cref="CityStreetTable"/>, give the street rows of the seeded City sectors,
///              which the former Python builder (<c>build_city_sectors.py</c>, deleted) built from the same documents, row for row, with three differences that come from
///              how <c>pdftotext</c> spaces the words and that the tests state one by one: the Python builder read the title of the
///              Bois de la Cambre document as a street, wrote two cells of a condition in words on the two sides of Chaussée de Vilvorde
///              (Laeken) and dropped the slash of "au / tot" on Square de Meeûs. Any other difference is shown street by street.
/// </summary>
public sealed class CityStreetTableParityTests
{
	#region Static Instances
	/// <summary>
	/// The streets that the C# builder reads differently from the seed, by sector: the French name of the street and the row the
	/// C# builder gives, or <see langword="null"/> when it gives none. Each difference is on a row that asks to check the signs, or on a
	/// row that is not a street, so the answers of the app do not change.
	/// </summary>
	private static readonly Dictionary<string, (string FrenchName, string? Read)> KnownDifferences = new(StringComparer.Ordinal)
	{
		["bois-cambre"] = ("Bois de la Cambre - Terkameren", null),
		["laeken"] = ("Chaussée de Vilvorde", "Chaussée de Vilvorde | Vilvoordsesteenweg |  | odd 'check: 2 jusqu'au Pont Van Praet / tot Van Praetbrug' | even 'check: 2 jusqu'au Pont Van Praet / tot Van Praetbrug' | whole True"),
		["schuman"] = ("Square de Meeûs", "Square de Meeûs | de Meeûssquare |  | odd 'check: 23 au / tot 40' | even 'check: 23 au / tot 40' | whole True"),
	};
	#endregion

	#region Tests
	/// <summary>
	/// Verifies that a recorded document gives the streets of its seeded sector, row for row.
	/// </summary>
	/// <param name="sectorId">The identifier of the sector.</param>
	[Theory]
	[InlineData("pentagone")]
	[InlineData("nord")]
	[InlineData("schuman")]
	[InlineData("louise")]
	[InlineData("roosevelt")]
	[InlineData("bois-cambre")]
	[InlineData("laeken")]
	[InlineData("heysel")]
	[InlineData("noh")]
	[InlineData("haren")]
	public void Parse_ARecordedDocument_ShouldGiveTheSeededStreets(string sectorId)
	{
		var seeded = RecordedCityDocuments.SeededSectors().Single(sector => string.Equals(sector.Id, sectorId, StringComparison.Ordinal));

		var streets = CityStreetTable.Parse(CityPdfText.Read(RecordedCityDocuments.Read(seeded.Sources[0].Url)));

		var difference = KnownDifferences.TryGetValue(sectorId, out var known) ? known : default;
		var read = streets.Where(street => !string.Equals(street.FrenchName, difference.FrenchName, StringComparison.Ordinal)).Select(Describe).ToList();
		var expected = seeded.Streets.Where(street => !string.Equals(street.FrenchName, difference.FrenchName, StringComparison.Ordinal)).Select(Describe).ToList();
		read.Except(expected, StringComparer.Ordinal).Should().BeEmpty("these streets are read but not seeded");
		expected.Except(read, StringComparer.Ordinal).Should().BeEmpty("these streets are seeded but not read");
		read.Should().Equal(expected);
		if (difference.FrenchName is not null)
		{
			streets.Where(street => string.Equals(street.FrenchName, difference.FrenchName, StringComparison.Ordinal)).Select(Describe).Should().BeEquivalentTo(difference.Read is null ? Array.Empty<string>() : new[] { difference.Read });
		}
	}

	/// <summary>
	/// Verifies that the seed holds the recorded documents and nothing else: the hash of each recorded file is the one the seed holds.
	/// </summary>
	[Fact]
	public void RecordedDocuments_ShouldBeTheOnesTheSeedWasBuiltFrom()
	{
		foreach (var sector in RecordedCityDocuments.SeededSectors())
		{
			RecordedCityDocuments.Sha256Of(sector.Sources[0].Url).Should().Be(sector.Sources[0].Sha256, sector.Id);
		}
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Writes a street as one line, so that a difference names the street.
	/// </summary>
	/// <param name="street">The street.</param>
	/// <returns>The names, the postcode and the two sides.</returns>
	private static string Describe(SectorStreet street)
	{
		return $"{street.FrenchName} | {street.DutchName} | {street.Postcode} | odd '{street.Odd}' | even '{street.Even}' | whole {street.EmptyMeansWholeSide}";
	}
	#endregion
}
