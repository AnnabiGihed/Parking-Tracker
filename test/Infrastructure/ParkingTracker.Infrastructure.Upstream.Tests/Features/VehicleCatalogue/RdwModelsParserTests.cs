using ParkingTracker.Domain.Features.VehicleCatalogue.Services;
using ParkingTracker.Domain.Features.VehicleCatalogue.ValueObjects;
using ParkingTracker.Infrastructure.Upstream.Features.VehicleCatalogue;

namespace ParkingTracker.Infrastructure.Upstream.Tests.Features.VehicleCatalogue;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Tests for <see cref="RdwModelsParser"/> and <see cref="RdwModelsRequest"/> (ADR-0048) on a trimmed recording of the
///              real RDW answer of 22 December 2026 (34 rows of Dacia, Tesla, Lynk and Co, Jaguar, Fiat and Hymer, among them the two
///              spellings of the Tesla models, the make written in front of the model, and a camper builder that is no curated make)
///              and on small documents for the malformed rows, the tie of two spellings and the row limit. The whole answer (4,657
///              rows, 460 KB) is not committed.
/// </summary>
public sealed class RdwModelsParserTests
{
	#region Constants
	/// <summary>
	/// The recording of 34 rows of the real answer, from the repository root.
	/// </summary>
	private const string SampleFixture = "test/fixtures/rdw-models/rdw-models.sample.json";

	/// <summary>
	/// The row limit of the tests, far above the size of the recording.
	/// </summary>
	private const int RowLimit = 1000;
	#endregion

	#region Static Instances
	/// <summary>
	/// The curated makes of the recording: the real seed entries for them, with their RDW spellings.
	/// </summary>
	private static readonly VehicleMakeResolver Makes = VehicleMakeResolver.Create(
	[
		new VehicleMakeEntry("dacia", "Dacia", []),
		new VehicleMakeEntry("fiat", "Fiat", []),
		new VehicleMakeEntry("jaguar", "Jaguar", ["Jaguar Cars", "Jaguar Land Rover"]),
		new VehicleMakeEntry("lynk-co", "Lynk & Co", ["Lynk and Co"]),
		new VehicleMakeEntry("tesla", "Tesla", ["Tesla Motors"]),
	]).Value;
	#endregion

	#region Fixture Tests
	/// <summary>
	/// Verifies that the recording gives the models of the five curated makes, the camper builder is dropped and counted by name,
	/// and nothing is skipped as malformed.
	/// </summary>
	[Fact]
	public void Parse_Sample_ShouldKeepTheCuratedMakesAndDropTheCamperBuilder()
	{
		var result = ParseSample();

		result.RowsRead.Should().Be(34);
		result.MalformedRows.Should().Be(0);
		result.UnresolvedRows.Should().Be(3);
		result.TopUnresolvedMakes.Should().Equal("HYMER=560");
		result.Rows.Select(row => row.MakeCode).Distinct(StringComparer.Ordinal).Should().Equal("dacia", "fiat", "jaguar", "lynk-co", "tesla");
	}

	/// <summary>
	/// Verifies that the two spellings of a Tesla model, and the two spellings of the make, become one model with the summed
	/// registrations, the earliest first year, the latest last year and the spelling that most cars carry.
	/// </summary>
	[Fact]
	public void Parse_TeslaSpellings_ShouldMergeIntoOneModelEach()
	{
		var tesla = ParseSample().Rows.Where(row => string.Equals(row.MakeCode, "tesla", StringComparison.Ordinal)).ToList();

		tesla.Select(row => row.Name).Should().Equal("MODEL 3", "MODEL Y", "MODEL S", "MODEL X", "ROADSTER");
		tesla[0].Should().Be(new VehicleModelEntry("tesla", "MODEL 3", 2017, 2026, 66257));
		tesla[1].Should().Be(new VehicleModelEntry("tesla", "MODEL Y", 2020, 2026, 63446));
		tesla[2].Should().Be(new VehicleModelEntry("tesla", "MODEL S", 2013, 2026, 9509));
		tesla[3].Should().Be(new VehicleModelEntry("tesla", "MODEL X", 2016, 2026, 4666));
	}

	/// <summary>
	/// Verifies that the make written in front of a model is removed, in every spelling of the make, and that a model that is the
	/// make alone keeps its name.
	/// </summary>
	[Fact]
	public void Parse_ModelsThatStartWithTheMake_ShouldStripTheMakeAndMergeWithTheBareModel()
	{
		var rows = ParseSample().Rows;

		rows.Where(row => string.Equals(row.MakeCode, "lynk-co", StringComparison.Ordinal)).Select(row => (row.Name, row.Registrations)).Should().Equal(("01", 37353), ("08", 923), ("02", 742));
		rows.Where(row => string.Equals(row.MakeCode, "fiat", StringComparison.Ordinal)).Select(row => (row.Name, row.Registrations)).Should().Equal(("500", 123205), ("PANDA", 84131), ("FIAT", 302));
		rows.Where(row => string.Equals(row.MakeCode, "jaguar", StringComparison.Ordinal)).Select(row => row.Name).Should().Equal("S-TYPE 2.5 V6 EXECUTIVE", "S-TYPE 2.5 V6", "S-TYPE 2.7D V6 EXECUTIVE");
	}

	/// <summary>
	/// Verifies that the models come ordered by make code, then the most registered first.
	/// </summary>
	[Fact]
	public void Parse_Sample_ShouldOrderByMakeThenRegistrationsDescending()
	{
		var rows = ParseSample().Rows;

		rows.Select(row => row.MakeCode).Should().BeInAscendingOrder(StringComparer.Ordinal);
		foreach (var make in rows.GroupBy(row => row.MakeCode, StringComparer.Ordinal))
		{
			make.Select(row => row.Registrations).Should().BeInDescendingOrder();
		}

		rows.First(row => string.Equals(row.MakeCode, "dacia", StringComparison.Ordinal)).Should().Be(new VehicleModelEntry("dacia", "SANDERO", 2008, 2026, 31096));
	}
	#endregion

	#region Spelling Tests
	/// <summary>
	/// Verifies that two spellings with the same number of cars are shown under the one that sorts first in ordinal order.
	/// </summary>
	[Fact]
	public void Parse_TwoSpellingsWithTheSameRegistrations_ShouldShowTheFirstInOrdinalOrder()
	{
		var result = Parse(Document(Row("FIAT", "Panda", "100", "20100101", "20150101"), Row("FIAT", "PANDA", "100", "20050101", "20201231")));

		result.Rows.Should().ContainSingle().Which.Should().Be(new VehicleModelEntry("fiat", "PANDA", 2005, 2020, 200));
	}

	/// <summary>
	/// Verifies that punctuation and spacing do not make two models: "ID.3" and "ID 3" are one key.
	/// </summary>
	[Fact]
	public void Parse_SpellingsThatDifferInPunctuation_ShouldMerge()
	{
		var result = Parse(Document(Row("FIAT", "TIPO.2", "70", "20100101", "20150101"), Row("FIAT", "TIPO 2", "60", "20100101", "20150101")));

		result.Rows.Should().ContainSingle().Which.Registrations.Should().Be(130);
		result.Rows[0].Name.Should().Be("TIPO.2");
	}

	/// <summary>
	/// Verifies that a make with no more than its own name in the model is left as it is, and that a repeated space is made single.
	/// </summary>
	[Fact]
	public void Parse_ModelWithRepeatedSpaces_ShouldBeMadeSingleSpaced()
	{
		var result = Parse(Document(Row("FIAT", "FIAT  500   ABARTH", "80", "20100101", "20150101")));

		result.Rows.Should().ContainSingle().Which.Name.Should().Be("500 ABARTH");
	}
	#endregion

	#region Years Tests
	/// <summary>
	/// Verifies that a date that is missing or has no plausible year leaves the year empty, and that a year from another row fills it.
	/// </summary>
	/// <param name="first">The first date of the row.</param>
	/// <param name="last">The last date of the row.</param>
	/// <param name="expectedFirst">The expected first year.</param>
	/// <param name="expectedLast">The expected last year.</param>
	[Theory]
	[InlineData("20100506", "20231201", 2010, 2023)]
	[InlineData("00000000", "abc", null, null)]
	[InlineData("2010", "20", 2010, null)]
	[InlineData("19000101", "21001231", 1900, 2100)]
	[InlineData("18991231", "21010101", null, null)]
	public void Parse_Dates_ShouldGiveTheYearsOrNone(string first, string last, int? expectedFirst, int? expectedLast)
	{
		var result = Parse(Document(Row("FIAT", "PANDA", "100", first, last)));

		result.Rows.Should().ContainSingle().Which.Should().Be(new VehicleModelEntry("fiat", "PANDA", expectedFirst, expectedLast, 100));
	}

	/// <summary>
	/// Verifies that a row with no dates at all is kept, with no years.
	/// </summary>
	[Fact]
	public void Parse_RowWithoutDates_ShouldBeKeptWithoutYears()
	{
		var result = Parse("[{\"merk\":\"FIAT\",\"handelsbenaming\":\"PANDA\",\"n\":\"100\"}]");

		result.Rows.Should().ContainSingle().Which.Should().Be(new VehicleModelEntry("fiat", "PANDA", null, null, 100));
	}

	/// <summary>
	/// Verifies that the count may come as a JSON number.
	/// </summary>
	[Fact]
	public void Parse_CountAsNumber_ShouldBeRead()
	{
		var result = Parse("[{\"merk\":\"FIAT\",\"handelsbenaming\":\"PANDA\",\"n\":120,\"first\":\"20100101\",\"last\":\"20150101\"}]");

		result.Rows.Should().ContainSingle().Which.Registrations.Should().Be(120);
	}
	#endregion

	#region Malformed Row Tests
	/// <summary>
	/// Verifies that a row without a usable make, model or count is skipped and counted without an exception, while the good row stays.
	/// </summary>
	/// <param name="row">The malformed row.</param>
	[Theory]
	[InlineData("{\"handelsbenaming\":\"PANDA\",\"n\":\"100\"}")]
	[InlineData("{\"merk\":\"  \",\"handelsbenaming\":\"PANDA\",\"n\":\"100\"}")]
	[InlineData("{\"merk\":\"FIAT\",\"n\":\"100\"}")]
	[InlineData("{\"merk\":\"FIAT\",\"handelsbenaming\":\"   \",\"n\":\"100\"}")]
	[InlineData("{\"merk\":\"FIAT\",\"handelsbenaming\":\"--\",\"n\":\"100\"}")]
	[InlineData("{\"merk\":\"FIAT\",\"handelsbenaming\":\"FIAT\"}")]
	[InlineData("{\"merk\":\"FIAT\",\"handelsbenaming\":\"PANDA\",\"n\":\"0\"}")]
	[InlineData("{\"merk\":\"FIAT\",\"handelsbenaming\":\"PANDA\",\"n\":\"-4\"}")]
	[InlineData("{\"merk\":\"FIAT\",\"handelsbenaming\":\"PANDA\",\"n\":\"many\"}")]
	[InlineData("{\"merk\":\"FIAT\",\"handelsbenaming\":\"PANDA\",\"n\":\"1.5\"}")]
	[InlineData("{\"merk\":\"FIAT\",\"handelsbenaming\":\"PANDA\",\"n\":\"99999999999\"}")]
	[InlineData("{\"merk\":\"FIAT\",\"handelsbenaming\":\"A MODEL NAME THAT IS FAR TOO LONG TO BE A MODEL OF ANY CAR AT ALL\",\"n\":\"100\"}")]
	[InlineData("{\"merk\":7,\"handelsbenaming\":\"PANDA\",\"n\":\"100\"}")]
	[InlineData("\"not an object\"")]
	public void Parse_MalformedRow_ShouldBeSkippedAndCounted(string row)
	{
		var result = Parse($"[{row},{Row("FIAT", "TIPO", "100", "20100101", "20150101")}]");

		result.Rows.Should().ContainSingle().Which.Name.Should().Be("TIPO");
		result.MalformedRows.Should().Be(1);
		result.UnresolvedRows.Should().Be(0);
		result.RowsRead.Should().Be(2);
	}
	#endregion

	#region Unresolved Make Tests
	/// <summary>
	/// Verifies that the rows of makes that are not curated are dropped, counted, and reported by name with the most registered
	/// first, at most ten of them.
	/// </summary>
	[Fact]
	public void Parse_UnknownMakes_ShouldBeDroppedAndTheTenLargestReported()
	{
		var rows = Enumerable.Range(1, 12).Select(index => Row($"MAKE{index:00}", "MODEL", (index * 100).ToString(System.Globalization.CultureInfo.InvariantCulture), "20100101", "20150101")).Append(Row("MAKE12", "OTHER", "5", "20100101", "20150101"));

		var result = Parse(Document([.. rows, Row("FIAT", "PANDA", "100", "20100101", "20150101")]));

		result.Rows.Should().ContainSingle();
		result.UnresolvedRows.Should().Be(13);
		result.TopUnresolvedMakes.Should().HaveCount(10);
		result.TopUnresolvedMakes.Should().StartWith(["MAKE12=1205", "MAKE11=1100", "MAKE10=1000"]);
		result.TopUnresolvedMakes[^1].Should().Be("MAKE03=300");
	}
	#endregion

	#region Failure Tests
	/// <summary>
	/// Verifies that an answer that is missing or is not an array of rows is a bad response, never an exception.
	/// </summary>
	/// <param name="body">The body of the answer.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("   ")]
	[InlineData("not json")]
	[InlineData("{\"error\":true}")]
	[InlineData("\"text\"")]
	public void Parse_AnswerThatIsNotAnArray_ShouldFailWithABadResponse(string? body)
	{
		var result = RdwModelsParser.Parse(body, Makes, RowLimit);

		result.IsFailure.Should().BeTrue();
		result.Error.Code.Should().Be("Rdw.BadResponse");
	}

	/// <summary>
	/// Verifies that an answer that reaches the row limit is refused, because it may have been cut, while one row fewer is accepted.
	/// </summary>
	[Fact]
	public void Parse_AnswerThatReachesTheRowLimit_ShouldBeRefused()
	{
		var body = Document(Row("FIAT", "PANDA", "100", "20100101", "20150101"), Row("FIAT", "TIPO", "100", "20100101", "20150101"));

		RdwModelsParser.Parse(body, Makes, 2).Error.Should().Be(RdwModelsParser.LimitReached);
		RdwModelsParser.Parse(body, Makes, 3).IsSuccess.Should().BeTrue();
		RdwModelsParser.LimitReached.Code.Should().NotEndWith(".Unavailable").And.NotEndWith(".Timeout", "a limit that was reached is not worth a retry");
	}

	/// <summary>
	/// Verifies that an empty array is a valid answer with no models, which the publication guard then refuses.
	/// </summary>
	[Fact]
	public void Parse_EmptyArray_ShouldGiveNoModels()
	{
		var result = Parse("[]");

		result.Rows.Should().BeEmpty();
		result.RowsRead.Should().Be(0);
	}

	/// <summary>
	/// Verifies that the parser refuses a missing resolver.
	/// </summary>
	[Fact]
	public void Parse_WithoutAResolver_ShouldThrow()
	{
		var act = () => RdwModelsParser.Parse("[]", null!, RowLimit);

		act.Should().Throw<ArgumentNullException>();
	}
	#endregion

	#region Request Tests
	/// <summary>
	/// Verifies that the request is the aggregate of the plan: the dataset, the passenger cars, the grouping, the threshold of 50
	/// cars, a fixed order and an explicit limit, every value encoded.
	/// </summary>
	[Fact]
	public void Address_ShouldBeTheEncodedAggregateOfThePassengerCars()
	{
		var address = new Uri(RdwModelsRequest.Address());
		var query = System.Web.HttpUtility.ParseQueryString(address.Query);

		address.GetLeftPart(UriPartial.Path).Should().Be("https://opendata.rdw.nl/resource/m9d7-ebf2.json");
		query["$select"].Should().Be("merk,handelsbenaming,count(*) as n,min(datum_eerste_toelating) as first,max(datum_eerste_toelating) as last");
		query["$where"].Should().Be("voertuigsoort='Personenauto'");
		query["$group"].Should().Be("merk,handelsbenaming");
		query["$having"].Should().Be("count(*)>=50");
		query["$order"].Should().Be("merk,handelsbenaming");
		query["$limit"].Should().Be("50000");
		address.Query.Should().NotContain(" ").And.NotContain("'");
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Parses the recording with the makes of the tests.
	/// </summary>
	/// <returns>The result of the parser.</returns>
	private static RdwModelsParse ParseSample() => Parse(File.ReadAllText(FixturePath(SampleFixture)));

	/// <summary>
	/// Parses a body with the makes of the tests and expects it to be accepted.
	/// </summary>
	/// <param name="body">The body.</param>
	/// <returns>The result of the parser.</returns>
	private static RdwModelsParse Parse(string body)
	{
		var result = RdwModelsParser.Parse(body, Makes, RowLimit);
		result.IsSuccess.Should().BeTrue(result.IsFailure ? result.Error.Message : string.Empty);
		return result.Value;
	}

	/// <summary>
	/// Makes the JSON of a document from its rows.
	/// </summary>
	/// <param name="rows">The JSON of each row.</param>
	/// <returns>The array.</returns>
	private static string Document(params string[] rows) => $"[{string.Join(',', rows)}]";

	/// <summary>
	/// Makes the JSON of one row as the register writes it, every value as text.
	/// </summary>
	/// <param name="make">The make.</param>
	/// <param name="model">The model.</param>
	/// <param name="count">The number of cars.</param>
	/// <param name="first">The first date of registration.</param>
	/// <param name="last">The last date of registration.</param>
	/// <returns>The JSON object.</returns>
	private static string Row(string make, string model, string count, string first, string last)
	{
		return $"{{\"merk\":\"{make}\",\"handelsbenaming\":\"{model}\",\"n\":\"{count}\",\"first\":\"{first}\",\"last\":\"{last}\"}}";
	}

	/// <summary>
	/// Looks for a file of the repository above the test output.
	/// </summary>
	/// <param name="relativePath">The path from the repository root.</param>
	/// <returns>The full path of the file.</returns>
	private static string FixturePath(string relativePath)
	{
		for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
		{
			var candidate = Path.Combine(directory.FullName, relativePath);
			if (File.Exists(candidate))
			{
				return candidate;
			}
		}

		throw new FileNotFoundException($"The fixture {relativePath} was not found above {AppContext.BaseDirectory}.");
	}
	#endregion
}
