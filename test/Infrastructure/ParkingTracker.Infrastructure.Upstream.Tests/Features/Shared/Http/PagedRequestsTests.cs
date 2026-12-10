using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using ParkingTracker.Infrastructure.Upstream.Features.Shared.Http;

namespace ParkingTracker.Infrastructure.Upstream.Tests.Features.Shared.Http;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for the paged requests of <see cref="SourceRequests.Page"/> and for <see cref="GeoBoxTiles"/>.
/// </summary>
public sealed class PagedRequestsTests
{
	#region Test Infrastructure
	/// <summary>
	/// The bounding box the tests ask about.
	/// </summary>
	private static readonly GeoBox Box = new(50.8243, 4.3591, 50.8257, 4.3621);

	/// <summary>
	/// The common start of every WFS request.
	/// </summary>
	private const string Prefix = "service=WFS&version=2.0.0&request=GetFeature&outputFormat=application/json";

	/// <summary>
	/// The bounding box text of <see cref="Box"/>.
	/// </summary>
	private const string BoxText = "50.824300,4.359100,50.825700,4.362100,urn:ogc:def:crs:EPSG::4326";
	#endregion

	#region Rules Page Tests
	/// <summary>
	/// Verifies the exact address of a page of the parking rules API, which pages with an offset.
	/// </summary>
	[Fact]
	public void RulesPage_ShouldBuildTheOffsetRequest()
	{
		SourceRequests.RulesPage(500, 250).Should().Be("https://api.mobility.brussels/datasets/v1/parking/collections/regulations_rules/items/?f=json&limit=250&offset=500");
	}

	/// <summary>
	/// Verifies that an offset below zero and a limit outside 1 to 500 are refused.
	/// </summary>
	/// <param name="offset">The offset.</param>
	/// <param name="limit">The limit.</param>
	[Theory]
	[InlineData(-1, 10)]
	[InlineData(0, 0)]
	[InlineData(0, 501)]
	public void RulesPage_OutOfRange_ShouldThrow(int offset, int limit)
	{
		var act = () => SourceRequests.RulesPage(offset, limit);

		act.Should().Throw<ArgumentOutOfRangeException>();
	}
	#endregion

	#region Filtered Page Tests
	/// <summary>
	/// Verifies the exact address of a filtered page: the filter is URL-encoded and replaces the box.
	/// </summary>
	[Fact]
	public void FilteredPage_ShouldBuildTheSortedPageRequestWithAnEncodedFilter()
	{
		SourceRequests.FilteredPage(WfsLayer.AddressPoints, "mu_id=7400", 5000, 5000).Should().Be(
			$"https://data.mobility.brussels/geoserver/bm_urbis/wfs?{Prefix}&typeNames=bm_urbis:urbadm_adpt&srsName=EPSG:3857&propertyName=adrn,geom,ogc_fid,mu_id&sortBy=ogc_fid+ASC&startIndex=5000&count=5000&cql_filter=mu_id%3D7400");
	}

	/// <summary>
	/// Verifies that the quotes of a text filter are encoded and that no box is sent.
	/// </summary>
	[Fact]
	public void FilteredPage_WithATextFilter_ShouldEncodeTheQuotesAndSendNoBox()
	{
		var address = SourceRequests.FilteredPage(WfsLayer.Zones, "mu_name_fr='BRUXELLES'", 0, 100);

		address.Should().EndWith("&cql_filter=mu_name_fr%3D%27BRUXELLES%27");
		address.Should().NotContain("bbox=");
	}

	/// <summary>
	/// Verifies that an empty filter, a start index below zero and a page size outside 1 to 5000 are refused.
	/// </summary>
	/// <param name="filter">The filter.</param>
	/// <param name="startIndex">The start index.</param>
	/// <param name="pageSize">The page size.</param>
	[Theory]
	[InlineData("", 0, 10)]
	[InlineData("mu_id=7400", -1, 10)]
	[InlineData("mu_id=7400", 0, 0)]
	[InlineData("mu_id=7400", 0, 5001)]
	public void FilteredPage_OutOfRange_ShouldThrow(string filter, int startIndex, int pageSize)
	{
		var act = () => SourceRequests.FilteredPage(WfsLayer.Zones, filter, startIndex, pageSize);

		act.Should().Throw<ArgumentException>();
	}
	#endregion

	#region Page Tests
	/// <summary>
	/// Verifies the exact address of a page of a layer without a property list.
	/// </summary>
	[Fact]
	public void Page_LayerWithoutProperties_ShouldBuildTheSortedPageRequest()
	{
		SourceRequests.Page(WfsLayer.Roadworks, Box, 10000, 5000).Should().Be(
			$"https://data.mobility.brussels/geoserver/ows?{Prefix}&typeNames=bm_osiris:chantiers_actu&srsName=EPSG:3857&sortBy=objectid+ASC&startIndex=10000&count=5000&bbox={BoxText}");
	}

	/// <summary>
	/// Verifies the exact address of a page of a layer with a property list.
	/// </summary>
	[Fact]
	public void Page_LayerWithProperties_ShouldAskForTheProperties()
	{
		SourceRequests.Page(WfsLayer.AddressPoints, Box, 0, 100).Should().Be(
			$"https://data.mobility.brussels/geoserver/bm_urbis/wfs?{Prefix}&typeNames=bm_urbis:urbadm_adpt&srsName=EPSG:3857&propertyName=adrn,geom,ogc_fid,mu_id&sortBy=ogc_fid+ASC&startIndex=0&count=100&bbox={BoxText}");
	}

	/// <summary>
	/// Verifies the exact address of a page of the municipality outlines, sorted by the national code.
	/// </summary>
	[Fact]
	public void Page_AreaOutlines_ShouldAskForTheNamesAndTheGeometrySortedByNationalCode()
	{
		SourceRequests.Page(WfsLayer.AreaOutlines, Box, 0, 5000).Should().Be(
			$"https://data.mobility.brussels/geoserver/bm_urbis/wfs?{Prefix}&typeNames=bm_urbis:urbadm_mu&srsName=EPSG:3857&propertyName=national_code,name_fr,name_nl,geom&sortBy=national_code+ASC&startIndex=0&count=5000&bbox={BoxText}");
	}

	/// <summary>
	/// Verifies that the sort key is written with a plus sign, as the other builders write their parameters, and not percent-encoded.
	/// </summary>
	[Fact]
	public void Page_AnyLayer_ShouldWriteTheSortOrderWithAPlus()
	{
		SourceRequests.Page(WfsLayer.Zones, Box, 0, 1).Should().Contain("&sortBy=id+ASC&").And.NotContain("%2B");
	}

	/// <summary>
	/// Verifies that an invalid start index is refused.
	/// </summary>
	[Fact]
	public void Page_NegativeStartIndex_ShouldThrow()
	{
		var act = () => SourceRequests.Page(WfsLayer.Zones, Box, -1, 10);

		act.Should().Throw<ArgumentOutOfRangeException>();
	}

	/// <summary>
	/// Verifies that a page size outside 1 to 5000 is refused.
	/// </summary>
	/// <param name="pageSize">The invalid page size.</param>
	[Theory]
	[InlineData(0)]
	[InlineData(-5)]
	[InlineData(5001)]
	public void Page_PageSizeOutOfRange_ShouldThrow(int pageSize)
	{
		var act = () => SourceRequests.Page(WfsLayer.Zones, Box, 0, pageSize);

		act.Should().Throw<ArgumentOutOfRangeException>();
	}
	#endregion

	#region Tile Tests
	/// <summary>
	/// Verifies an exact division: tiles are row-major, equal and share only edges.
	/// </summary>
	[Fact]
	public void Split_ExactDivision_ShouldReturnRowMajorTiles()
	{
		var tiles = GeoBoxTiles.Split(new GeoBox(0, 0, 2, 4), 1);

		tiles.Should().HaveCount(8);
		tiles[0].Should().Be(new GeoBox(0, 0, 1, 1));
		tiles[1].Should().Be(new GeoBox(0, 1, 1, 2));
		tiles[4].Should().Be(new GeoBox(1, 0, 2, 1));
		tiles[7].Should().Be(new GeoBox(1, 3, 2, 4));
	}

	/// <summary>
	/// Verifies a non-exact division: tiles are never larger than the span and their union is the envelope.
	/// </summary>
	[Fact]
	public void Split_NonExactDivision_ShouldCoverTheEnvelope()
	{
		var envelope = new GeoBox(50.76, 4.24, 50.92, 4.50);

		var tiles = GeoBoxTiles.Split(envelope, 0.1);

		tiles.Should().HaveCount(6);
		tiles.Min(t => t.South).Should().Be(envelope.South);
		tiles.Min(t => t.West).Should().Be(envelope.West);
		tiles.Max(t => t.North).Should().Be(envelope.North);
		tiles.Max(t => t.East).Should().Be(envelope.East);
		tiles.Should().OnlyContain(t => (t.North - t.South) <= 0.1 + 1e-9 && (t.East - t.West) <= 0.1 + 1e-9);
		tiles.Sum(t => (t.North - t.South) * (t.East - t.West)).Should().BeApproximately((envelope.North - envelope.South) * (envelope.East - envelope.West), 1e-9);
	}

	/// <summary>
	/// Verifies that a span larger than the envelope gives the envelope itself.
	/// </summary>
	[Fact]
	public void Split_SpanLargerThanEnvelope_ShouldReturnOneTile()
	{
		GeoBoxTiles.Split(Box, 1).Should().ContainSingle().Which.Should().Be(Box);
	}

	/// <summary>
	/// Verifies that a span that is not a positive number is refused.
	/// </summary>
	/// <param name="span">The invalid span.</param>
	[Theory]
	[InlineData(0)]
	[InlineData(-1)]
	[InlineData(double.NaN)]
	[InlineData(double.PositiveInfinity)]
	public void Split_InvalidSpan_ShouldThrow(double span)
	{
		var act = () => GeoBoxTiles.Split(Box, span);

		act.Should().Throw<ArgumentOutOfRangeException>();
	}
	#endregion
}
