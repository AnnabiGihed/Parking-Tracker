using ParkingTracker.Domain.Features.Shared.ValueObjects.Mercator;
using ParkingTracker.Infrastructure.Upstream.Features.Areas;

namespace ParkingTracker.Infrastructure.Upstream.Tests.Features.Areas;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="AreaOutlineParser"/> on a trimmed page of the UrbIS <c>urbadm_mu</c> layer (the recorded
///              properties and the MultiPolygon type, with small rings instead of the thousands of vertices of the real outlines):
///              the fields and the shape are read, and an unknown national code, a feature without a polygon or an unexpected answer
///              fails the whole answer instead of dropping a municipality.
/// </summary>
public sealed class AreaOutlineParserTests
{
	#region Test Infrastructure
	/// <summary>
	/// A trimmed multi-polygon: one small ring.
	/// </summary>
	private const string Ring = "{\"type\":\"MultiPolygon\",\"coordinates\":[[[[485000.5,6590000.25],[485100.5,6590000.25],[485100.5,6590100.25],[485000.5,6590100.25],[485000.5,6590000.25]]]]}";

	/// <summary>
	/// Creates the JSON of one municipality feature as UrbIS sends it.
	/// </summary>
	/// <param name="nationalCode">The national code property, as JSON text.</param>
	/// <param name="geometry">The geometry JSON.</param>
	/// <returns>Feature JSON.</returns>
	private static string Feature(string nationalCode, string geometry = Ring)
	{
		return $"{{\"type\":\"Feature\",\"id\":\"urbadm_mu.1\",\"geometry\":{geometry},\"properties\":{{\"name_fr\":\"Anderlecht\",\"name_nl\":\"Anderlecht\",\"national_code\":{nationalCode}}}}}";
	}

	/// <summary>
	/// Wraps features in a feature collection.
	/// </summary>
	/// <param name="features">Feature JSON texts.</param>
	/// <returns>Collection JSON.</returns>
	private static string Collection(params string[] features) => $"{{\"type\":\"FeatureCollection\",\"features\":[{string.Join(",", features)}]}}";
	#endregion

	#region Parse Tests
	/// <summary>
	/// Verifies that the area, the codes, the names and the shape of an outline are read, in the order UrbIS sent them.
	/// </summary>
	[Fact]
	public void Parse_Page_ShouldReadEveryOutline()
	{
		var result = AreaOutlineParser.Parse(Collection(Feature("\"21001\""), Feature("\"21004\"")));

		result.Value.Select(outline => outline.Area.Value).Should().Equal("anderlecht", "bruxelles");
		var first = result.Value[0];
		first.NationalCode.Should().Be("21001");
		first.FrenchName.Should().Be("Anderlecht");
		first.DutchName.Should().Be("Anderlecht");
		first.Shape.Bounds.Should().Be(new MercatorBounds(485000.5, 6590000.25, 485100.5, 6590100.25));
	}

	/// <summary>
	/// Verifies that a national code sent as a number is accepted like the text.
	/// </summary>
	[Fact]
	public void Parse_NumericNationalCode_ShouldBeRead()
	{
		var result = AreaOutlineParser.Parse(Collection(Feature("21019")));

		result.Value.Single().Area.Value.Should().Be("woluwe-pierre");
	}

	/// <summary>
	/// Verifies that a national code outside the 19 municipalities fails the whole answer.
	/// </summary>
	[Fact]
	public void Parse_UnknownNationalCode_ShouldFailTheWholeAnswer()
	{
		var result = AreaOutlineParser.Parse(Collection(Feature("\"21001\""), Feature("\"21099\"")));

		result.IsFailure.Should().BeTrue();
		result.Error.Code.Should().Be("Urbis.BadResponse");
	}

	/// <summary>
	/// Verifies that a feature without a polygon, with no geometry or with a missing code fails the whole answer.
	/// </summary>
	/// <param name="feature">The feature JSON.</param>
	[Theory]
	[MemberData(nameof(UnusableFeatures))]
	public void Parse_FeatureWithoutAPolygonOrACode_ShouldFail(string feature)
	{
		var result = AreaOutlineParser.Parse(Collection(feature));

		result.Error.Code.Should().Be("Urbis.BadResponse");
	}

	/// <summary>
	/// Verifies that an answer that is not a feature collection, is not JSON, or has a malformed ring is a bad response.
	/// </summary>
	/// <param name="json">The answer.</param>
	[Theory]
	[InlineData("{}")]
	[InlineData("not json")]
	[InlineData("{\"features\":[{\"geometry\":{\"type\":\"MultiPolygon\",\"coordinates\":[[[[1]]]]},\"properties\":{\"national_code\":\"21001\"}}]}")]
	public void Parse_MalformedAnswer_ShouldFail(string json)
	{
		var result = AreaOutlineParser.Parse(json);

		result.Error.Code.Should().Be("Urbis.BadResponse");
	}
	#endregion

	#region CheckComplete Tests
	/// <summary>
	/// Verifies that the 19 municipalities, each once, are a complete set.
	/// </summary>
	[Fact]
	public void CheckComplete_EveryMunicipalityOnce_ShouldSucceed()
	{
		var outlines = AreaOutlineParser.Parse(Collection(AllCodes().Select(code => Feature($"\"{code}\"")).ToArray())).Value;

		AreaOutlineParser.CheckComplete([.. outlines]).IsSuccess.Should().BeTrue();
	}

	/// <summary>
	/// Verifies that a set missing a municipality, or naming one twice in its place, is a bad response.
	/// </summary>
	/// <param name="duplicate">Whether the missing municipality is replaced by a second copy of another one.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void CheckComplete_MissingOrDuplicatedMunicipality_ShouldFail(bool duplicate)
	{
		var codes = AllCodes().Where(code => !string.Equals(code, "21009", StringComparison.Ordinal)).ToList();
		if (duplicate)
		{
			codes.Add("21004");
		}

		var outlines = AreaOutlineParser.Parse(Collection(codes.Select(code => Feature($"\"{code}\"")).ToArray())).Value;

		AreaOutlineParser.CheckComplete([.. outlines]).Error.Code.Should().Be("Urbis.BadResponse");
	}
	#endregion

	#region Test Data
	/// <summary>
	/// Gets the features that cannot be an outline.
	/// </summary>
	public static TheoryData<string> UnusableFeatures => new()
	{
		Feature("\"21001\"", "{\"type\":\"Point\",\"coordinates\":[1,2]}"),
		Feature("\"21001\"", "null"),
		"{\"type\":\"Feature\",\"geometry\":" + Ring + ",\"properties\":{\"name_fr\":\"X\"}}",
	};

	/// <summary>
	/// Gives the national codes of the 19 municipalities, 21001 to 21019.
	/// </summary>
	/// <returns>The codes.</returns>
	private static IEnumerable<string> AllCodes() => Enumerable.Range(21001, 19).Select(code => code.ToString(System.Globalization.CultureInfo.InvariantCulture));
	#endregion
}
