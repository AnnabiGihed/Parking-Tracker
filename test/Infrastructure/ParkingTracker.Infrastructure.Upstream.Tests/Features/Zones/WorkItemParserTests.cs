using ParkingTracker.Domain.Features.Zones.ValueObjects.Works;
using ParkingTracker.Infrastructure.Upstream.Features.Zones;

namespace ParkingTracker.Infrastructure.Upstream.Tests.Features.Zones;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : Unit tests for <see cref="WorkItemParser"/>: which roadworks and events are running at a moment, how their
///              fields are read and whether their geometry is points or a surface.
/// </summary>
public sealed class WorkItemParserTests
{
	#region Test Infrastructure
	/// <summary>
	/// The moment the tests run at.
	/// </summary>
	private static readonly DateTimeOffset Now = new(2026, 11, 17, 11, 0, 0, TimeSpan.FromHours(1));

	/// <summary>
	/// A point as GeoJSON.
	/// </summary>
	private const string Point = "{\"type\":\"Point\",\"coordinates\":[485000,6590000]}";

	/// <summary>
	/// Wraps one feature per property text in a feature collection.
	/// </summary>
	/// <param name="geometry">Geometry JSON shared by every feature.</param>
	/// <param name="properties">The properties of the feature.</param>
	/// <returns>Collection JSON.</returns>
	private static string Collection(string geometry, params string[] properties)
	{
		return "{\"features\":[" + string.Join(",", properties.Select(p => $"{{\"geometry\":{geometry},\"properties\":{{{p}}}}}")) + "]}";
	}

	#endregion

	#region Roadworks Tests
	/// <summary>
	/// Verifies that sites that ended, or have not started, are left out and that the running ones keep their fields.
	/// </summary>
	[Fact]
	public void ParseRoadworks_Sites_ShouldKeepOnlyTheRunningOnes()
	{
		var json = Collection(
			Point,
			"\"nature_fr\":\"Travaux\",\"road_impl_fr\":\"Rue du Méridien\",\"str_start_date\":\"01/10/2026\",\"str_end_date\":\"18/12/2026\"",
			"\"nature_fr\":\"Fini\",\"str_end_date\":\"16/11/2026\"",
			"\"nature_fr\":\"Bientôt\",\"str_start_date\":\"18/11/2026\"",
			"\"str_end_date\":\"17/11/2026\"");

		var result = WorkItemParser.ParseRoadworks(json, Now);

		result.Value.Select(item => item.Title).Should().Equal("Travaux", string.Empty);
		var first = result.Value[0];
		(first.Kind, first.Where, first.To).Should().Be((WorkKind.Works, "Rue du Méridien", "2026-12-18"));
		first.Points.Should().ContainSingle();
		first.Surface.Should().BeNull();
	}

	/// <summary>
	/// Verifies that the place name falls back to the second field when the first is missing.
	/// </summary>
	[Fact]
	public void ParseRoadworks_NoRoadName_ShouldUseTheNameField()
	{
		var json = Collection(Point, "\"nature_fr\":\"Travaux\",\"nom_fr\":\"Chantier X\"");

		WorkItemParser.ParseRoadworks(json, Now).Value.Single().Where.Should().Be("Chantier X");
	}

	/// <summary>
	/// Verifies that an area-shaped site has a surface and no points.
	/// </summary>
	[Fact]
	public void ParseRoadworks_PolygonSite_ShouldHaveASurface()
	{
		const string polygon = "{\"type\":\"Polygon\",\"coordinates\":[[[0,0],[1,0],[1,1],[0,0]]]}";

		var item = WorkItemParser.ParseRoadworks(Collection(polygon, "\"nature_fr\":\"Travaux\""), Now).Value.Single();

		item.Points.Should().BeNull();
		item.Surface!.Polygons.Should().HaveCount(1);
	}

	/// <summary>
	/// Verifies that a malformed site that is not running does not fail the composed parse, as before the split, while the
	/// candidates, which build every site, fail.
	/// </summary>
	[Fact]
	public void ParseRoadworks_MalformedSiteOutOfForce_ShouldBeSkippedButFailTheCandidates()
	{
		const string broken = "{\"type\":\"Point\",\"coordinates\":\"bad\"}";
		var json = "{\"features\":["
			+ $"{{\"geometry\":{Point},\"properties\":{{\"nature_fr\":\"Ok\"}}}},"
			+ $"{{\"geometry\":{broken},\"properties\":{{\"nature_fr\":\"Fini\",\"str_end_date\":\"16/11/2026\"}}}}"
			+ "]}";

		WorkItemParser.ParseRoadworks(json, Now).Value.Select(item => item.Title).Should().Equal("Ok");
		WorkItemParser.ParseRoadworkCandidates(json).Error.Code.Should().Be("Mobility.BadResponse");
	}

	/// <summary>
	/// Verifies that the site candidates keep sites that are not running today.
	/// </summary>
	[Fact]
	public void ParseRoadworkCandidates_OutOfForceSites_ShouldBeKept()
	{
		var json = Collection(
			Point,
			"\"nature_fr\":\"Fini\",\"str_end_date\":\"16/11/2026\"",
			"\"nature_fr\":\"Bientôt\",\"str_start_date\":\"18/11/2026\"");

		var candidates = WorkItemParser.ParseRoadworkCandidates(json).Value;

		candidates.Select(candidate => candidate.Item.Title).Should().Equal("Fini", "Bientôt");
		(candidates[0].EndsAt, candidates[1].StartsAt).Should().Be(("2026-11-16", "2026-11-18"));
	}

	/// <summary>
	/// Verifies that the site candidates filtered at a moment equal the composed parse, around the start and end days.
	/// </summary>
	/// <param name="instant">The moment to compare at, as ISO text with offset.</param>
	[Theory]
	[InlineData("2026-09-30T23:59:59.000+02:00")]
	[InlineData("2026-10-01T00:00:00.000+02:00")]
	[InlineData("2026-11-17T11:00:00.000+01:00")]
	[InlineData("2026-12-18T23:59:59.000+01:00")]
	[InlineData("2026-12-19T00:00:00.000+01:00")]
	public void RoadworksInForce_AtAnyMoment_ShouldEqualParseRoadworks(string instant)
	{
		var now = DateTimeOffset.Parse(instant, System.Globalization.CultureInfo.InvariantCulture);
		var json = Collection(
			Point,
			"\"nature_fr\":\"A\",\"str_start_date\":\"01/10/2026\",\"str_end_date\":\"18/12/2026\"",
			"\"nature_fr\":\"Open\"",
			"\"nature_fr\":\"Fini\",\"str_end_date\":\"16/11/2026\"");

		var composed = WorkItemParser.ParseRoadworks(json, now).Value;
		var split = WorkItemParser.RoadworksInForce(WorkItemParser.ParseRoadworkCandidates(json).Value, now);

		split.Select(item => item.Title).Should().Equal(composed.Select(item => item.Title));
	}

	#endregion

	#region Event Tests
	/// <summary>
	/// Verifies that inactive events, events that ended and events that have not started are left out.
	/// </summary>
	[Fact]
	public void ParseEvents_Events_ShouldKeepOnlyTheRunningOnes()
	{
		var json = Collection(
			Point,
			"\"type_fr\":\" Manifestation \",\"location_fr\":\"Place X\",\"start_time\":\"2026-11-17T08:00:00Z\",\"end_time\":\"2026-11-18T20:00:00Z\"",
			"\"type_fr\":\"Inactif\",\"is_active\":false",
			"\"type_fr\":\"Passé\",\"end_time\":\"2026-11-17T09:59:59Z\"",
			"\"type_fr\":\"Futur\",\"start_time\":\"2026-11-17T10:00:01Z\"");

		var result = WorkItemParser.ParseEvents(json, Now);

		var item = result.Value.Should().ContainSingle().Subject;
		(item.Kind, item.Title, item.Where, item.To).Should().Be((WorkKind.Event, "Manifestation", "Place X", "2026-11-18"));
	}

	/// <summary>
	/// Verifies that an event without a type is stored with an empty title, which the phone and the notes write in the language of the driver.
	/// </summary>
	[Fact]
	public void ParseEvents_WithoutType_ShouldStoreAnEmptyTitle()
	{
		var json = Collection(Point, "\"location_fr\":\"Place X\",\"end_time\":\"2026-11-18T20:00:00Z\"");

		var result = WorkItemParser.ParseEvents(json, Now);

		result.Value.Should().ContainSingle().Which.Title.Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that the event candidates keep out-of-force events but not the switched-off ones.
	/// </summary>
	[Fact]
	public void ParseEventCandidates_OutOfForceEvents_ShouldBeKept()
	{
		var json = Collection(
			Point,
			"\"type_fr\":\"Inactif\",\"is_active\":false",
			"\"type_fr\":\"Passé\",\"end_time\":\"2026-11-17T09:59:59Z\"",
			"\"type_fr\":\"Futur\",\"start_time\":\"2026-11-17T10:00:01Z\"");

		var candidates = WorkItemParser.ParseEventCandidates(json).Value;

		candidates.Select(candidate => candidate.Item.Title).Should().Equal("Passé", "Futur");
		(candidates[0].EndsAt, candidates[1].StartsAt).Should().Be(("2026-11-17T09:59:59Z", "2026-11-17T10:00:01Z"));
	}

	/// <summary>
	/// Verifies that the event candidates filtered at a moment equal the composed parse, around the start and end boundaries.
	/// </summary>
	/// <param name="instant">The moment to compare at, as ISO text with offset.</param>
	[Theory]
	[InlineData("2026-11-17T07:59:59.999+00:00")]
	[InlineData("2026-11-17T08:00:00.000+00:00")]
	[InlineData("2026-11-17T12:00:00.000+01:00")]
	[InlineData("2026-11-18T20:00:00.000+00:00")]
	[InlineData("2026-11-18T20:00:00.001+00:00")]
	[InlineData("2027-01-01T00:00:00.000+00:00")]
	public void EventsInForce_AtAnyMoment_ShouldEqualParseEvents(string instant)
	{
		var now = DateTimeOffset.Parse(instant, System.Globalization.CultureInfo.InvariantCulture);
		var json = Collection(
			Point,
			"\"type_fr\":\"A\",\"start_time\":\"2026-11-17T08:00:00.000Z\",\"end_time\":\"2026-11-18T20:00:00.000Z\"",
			"\"type_fr\":\"Open\"",
			"\"type_fr\":\"Inactif\",\"is_active\":false");

		var composed = WorkItemParser.ParseEvents(json, now).Value;
		var split = WorkItemParser.EventsInForce(WorkItemParser.ParseEventCandidates(json).Value, now);

		split.Select(item => item.Title).Should().Equal(composed.Select(item => item.Title));
	}

	/// <summary>
	/// Verifies that a malformed event that is not running does not fail the composed parse, as before the split, while the
	/// candidates, which build every event, fail.
	/// </summary>
	[Fact]
	public void ParseEvents_MalformedEventOutOfForce_ShouldBeSkippedButFailTheCandidates()
	{
		const string broken = "{\"type\":\"Point\",\"coordinates\":\"bad\"}";
		var json = "{\"features\":["
			+ $"{{\"geometry\":{Point},\"properties\":{{\"type_fr\":\"Ok\"}}}},"
			+ $"{{\"geometry\":{broken},\"properties\":{{\"type_fr\":\"Passé\",\"end_time\":\"2026-11-17T09:59:59Z\"}}}}"
			+ "]}";

		WorkItemParser.ParseEvents(json, Now).Value.Select(item => item.Title).Should().Equal("Ok");
		WorkItemParser.ParseEventCandidates(json).Error.Code.Should().Be("Mobility.BadResponse");
	}

	/// <summary>
	/// Verifies that an answer that is not a feature collection is a bad-response failure naming the data.
	/// </summary>
	[Fact]
	public void ParseEvents_UnexpectedAnswer_ShouldFail()
	{
		var result = WorkItemParser.ParseEvents("[]", Now);

		result.Error.Code.Should().Be("Mobility.BadResponse");
		result.Error.Message.Should().Be("traffic events: unexpected answer");
	}

	#endregion
}
