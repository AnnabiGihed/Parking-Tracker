using System.Globalization;
using System.Text.Json;
using ParkingTracker.Application.Features.SpotDecisions.Queries.DecideSpot;
using ParkingTracker.Application.Features.SpotDecisions.Queries.FindFreeSpots;
using ParkingTracker.Application.Features.SpotDecisions.Queries.GetAreaStatuses;
using ParkingTracker.Application.Features.SpotDecisions.Texts;
using ParkingTracker.Infrastructure.Tests.Features.SpotDecisions.Parity;
using ParkingTracker.Infrastructure.Tests.Features.SpotDecisions.TestDoubles;
using ParkingTracker.Testing.PostgreSql;

namespace ParkingTracker.Api.E2E.Tests.Features.ApiModeParity;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : API-mode parity (architecture 6.7, exit criterion 1 of S6): for every place recorded from <c>live.js</c>, the
///              recorded answers go through the shared parsers, the COPY stager and the publication into PostGIS, out through the
///              API endpoints, and back through the phone's adapter into the unchanged decision code, which must give the same
///              verdict, title and plain-text texts as <c>live.js</c> and the same result of the official-document check. The
///              requests are not compared, the adapter asks the API, not the upstream services.
///
///              One text difference is accepted: when a source failed upstream in the recording, the API has no data for it and
///              answers that it is out of date, so only the failure message inside the text differs. The scenarios that hit it
///              are the ones with a recorded failure: <c>source-failed</c> (parking.brussels answered HTTP 500 for the zones).
///              Every other text is compared as it is.
/// </summary>
[Collection(PostgisServerGroup.Name)]
public sealed class ApiModeParityTests
{
	#region Constants
	/// <summary>
	/// The reason given when two coordinates differ slightly.
	/// </summary>
	private const string CoordinateToleranceMessage = "the recorded and the computed positions differ by less than a micrometre of arc";
	#endregion

	#region Static Instances
	/// <summary>
	/// The language the recorded texts of <c>live.js</c> are in.
	/// </summary>
	private static readonly CultureInfo English = CultureInfo.GetCultureInfo("en");
	#endregion

	#region Fields
	/// <summary>
	/// The shared server.
	/// </summary>
	private readonly PostgisServer server;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="ApiModeParityTests"/> class.
	/// </summary>
	/// <param name="server">The shared server.</param>
	public ApiModeParityTests(PostgisServer server)
	{
		this.server = server;
	}
	#endregion

	#region Test Infrastructure
	/// <summary>
	/// Names the recorded <c>decide</c> scenarios, for the theory below.
	/// </summary>
	/// <returns>One row per scenario.</returns>
	public static IEnumerable<object[]> DecideScenarios() => ParityScenario.NamesOfKind("decide");

	/// <summary>
	/// Names the recorded <c>freeSpots</c> scenarios, for the theory below.
	/// </summary>
	/// <returns>One row per scenario.</returns>
	public static IEnumerable<object[]> FreeSpotScenarios() => ParityScenario.NamesOfKind("freeSpots");

	/// <summary>
	/// Names the recorded <c>area</c> scenarios, for the theory below.
	/// </summary>
	/// <returns>One row per scenario.</returns>
	public static IEnumerable<object[]> AreaScenarios() => ParityScenario.NamesOfKind("area");

	/// <summary>
	/// Asserts that the official list check gave the recorded outcome.
	/// </summary>
	/// <param name="harness">Harness that serves the recorded scenario through the API.</param>
	/// <returns>A task that completes when the outcome was compared.</returns>
	private static async Task AssertSameOfficialListAsync(ApiModeHarness harness)
	{
		var expected = harness.Scenario.OfficialList;
		if (expected.ValueKind != JsonValueKind.Object)
		{
			return;
		}

		var context = await harness.Contexts.CreateAsync(harness.Clock.GetLocalNow(), CancellationToken.None).ConfigureAwait(false);
		var actual = context.Value.OfficialList!;
		actual.State.ToString().ToLowerInvariant().Should().Be(expected.GetProperty("status").GetString());
		actual.Document.Should().Be(expected.GetProperty("document").GetString());
		actual.DocumentDate.Should().Be(expected.GetProperty("date").GetString());
		harness.Data.Normalise(actual.Why).Should().Be(harness.Data.Normalise(expected.GetProperty("why").GetString()));
	}

	/// <summary>
	/// Reads an identifier that may be null.
	/// </summary>
	/// <param name="value">JSON value of the identifier.</param>
	/// <returns>The identifier, or <see langword="null"/>.</returns>
	private static string? IdentifierOf(JsonElement value) => value.ValueKind == JsonValueKind.Null ? null : value.GetRawText();
	#endregion

	#region Decide Tests
	/// <summary>
	/// Verifies that a recorded decision through the API gives the verdict, title, detail, notes, tariff and zone <c>live.js</c> gave.
	/// </summary>
	/// <param name="name">The recorded scenario.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[MemberData(nameof(DecideScenarios))]
	public async Task DecideSpot_RecordedScenarioThroughTheApi_ShouldGiveTheAnswerOfLiveJs(string name)
	{
		await using var harness = await ApiModeHarness.StartAsync(server, ParityScenario.Load(name));
		var handler = new DecideSpotQueryHandler(harness.Contexts, harness.Runner, new StaticNetworkStatus(true), harness.Clock);
		var point = harness.Scenario.Point;

		var result = await handler.Handle(new DecideSpotQuery(point.Latitude, point.Longitude, harness.Scenario.Accuracy), CancellationToken.None);

		result.IsSuccess.Should().BeTrue();
		var expected = harness.Scenario.Expected;
		var decision = result.Value;
		var data = harness.Data;
		decision.Status.ToString().ToLowerInvariant().Should().Be(expected.GetProperty("status").GetString());
		data.Normalise(DecisionTextFormatter.Title(decision, English)).Should().Be(data.Normalise(expected.GetProperty("title").GetString()));
		data.Normalise(DecisionTextFormatter.Detail(decision, English)).Should().Be(data.Normalise(expected.GetProperty("detail").GetString()));
		DecisionTextFormatter.Notes(decision, English).Select(data.Normalise).Should().Equal(expected.GetProperty("notes").EnumerateArray().Select(note => data.Normalise(note.GetString())));
		DecisionTextFormatter.Tariff(decision, English).Should().Be(expected.GetProperty("tariff").GetString());
		decision.Zone?.Surface.Id.Should().Be(IdentifierOf(expected.GetProperty("zoneId")));
		decision.Zone?.Surface.FrenchName.Should().Be(expected.GetProperty("zoneStreet").GetString());
		(decision.Zone is null).Should().Be(expected.GetProperty("zoneId").ValueKind == JsonValueKind.Null);
		await AssertSameOfficialListAsync(harness);
	}
	#endregion

	#region Free Spot Tests
	/// <summary>
	/// Verifies that the free-spot search through the API finds the spots <c>live.js</c> found, in the same order.
	/// </summary>
	/// <param name="name">The recorded scenario.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[MemberData(nameof(FreeSpotScenarios))]
	public async Task FindFreeSpots_RecordedScenarioThroughTheApi_ShouldFindTheSpotsOfLiveJs(string name)
	{
		await using var harness = await ApiModeHarness.StartAsync(server, ParityScenario.Load(name));
		var handler = new FindFreeSpotsQueryHandler(harness.Contexts, harness.Areas, harness.Clock);
		var point = harness.Scenario.Point;

		var result = await handler.Handle(new FindFreeSpotsQuery(point.Latitude, point.Longitude), CancellationToken.None);

		result.IsSuccess.Should().BeTrue();
		var expected = harness.Scenario.Expected.EnumerateArray().ToList();
		result.Value.Should().HaveCount(expected.Count);
		for (var i = 0; i < expected.Count; i++)
		{
			var spot = result.Value[i];
			spot.Street.Should().Be(expected[i].GetProperty("street").GetString());
			spot.Commune.Should().Be(expected[i].GetProperty("commune").GetString());
			spot.Label.Should().Be(expected[i].GetProperty("label").GetString());
			spot.Point.Latitude.Should().BeApproximately(expected[i].GetProperty("lat").GetDouble(), 1e-9, CoordinateToleranceMessage);
			spot.Point.Longitude.Should().BeApproximately(expected[i].GetProperty("lon").GetDouble(), 1e-9, CoordinateToleranceMessage);
			spot.Metres.Should().BeApproximately(expected[i].GetProperty("metres").GetDouble(), 1e-6);
		}

		await AssertSameOfficialListAsync(harness);
	}
	#endregion

	#region Area Tests
	/// <summary>
	/// Verifies that the surfaces of an area through the API get the kind, colour and covered house numbers <c>live.js</c> gave them.
	/// </summary>
	/// <param name="name">The recorded scenario.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[MemberData(nameof(AreaScenarios))]
	public async Task GetAreaStatuses_RecordedScenarioThroughTheApi_ShouldGiveTheSurfaceStatusesOfLiveJs(string name)
	{
		await using var harness = await ApiModeHarness.StartAsync(server, ParityScenario.Load(name));
		var handler = new GetAreaStatusesQueryHandler(harness.Contexts, harness.Areas, harness.Clock);
		var point = harness.Scenario.Point;
		const double delta = 0.0012;

		var result = await handler.Handle(
			new GetAreaStatusesQuery(point.Latitude - delta, point.Longitude - (delta * 1.6), point.Latitude + delta, point.Longitude + (delta * 1.6)),
			CancellationToken.None);

		result.IsSuccess.Should().BeTrue();
		var expected = harness.Scenario.Expected.EnumerateArray().ToList();
		result.Value.Should().HaveCount(expected.Count);
		for (var i = 0; i < expected.Count; i++)
		{
			var status = result.Value[i];
			status.Surface.Id.Should().Be(IdentifierOf(expected[i].GetProperty("id")));
			status.Kind.ToString().ToLowerInvariant().Should().Be(expected[i].GetProperty("kind").GetString());
			status.Color.Should().Be(expected[i].GetProperty("color").GetString());
			status.Surface.FrenchName.Should().Be(expected[i].GetProperty("street").GetString());
			status.Street?.FrenchName.Should().Be(expected[i].GetProperty("label").GetString());
			(status.Street is null).Should().Be(expected[i].GetProperty("label").ValueKind == JsonValueKind.Null);
			status.Near.Should().HaveCount(expected[i].GetProperty("near").GetInt32());
			status.Near.Count(near => near.IsCovered).Should().Be(expected[i].GetProperty("covered").GetInt32());
		}

		await AssertSameOfficialListAsync(harness);
	}
	#endregion
}
