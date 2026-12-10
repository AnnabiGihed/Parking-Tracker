using System.Globalization;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using ParkingTracker.Backend.Application.Features.CoverageAreas.Abstractions;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Abstractions;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Models;
using ParkingTracker.Backend.Application.Features.PublishedData.Errors;
using ParkingTracker.Backend.Application.Features.PublishedData.Models;
using ParkingTracker.Backend.Application.Features.PublishedData.Queries.GetFreshness;
using ParkingTracker.Backend.Application.Features.PublishedData.Queries.GetMailleOptions;
using ParkingTracker.Backend.Application.Features.PublishedData.Queries.GetMailles;
using ParkingTracker.Backend.Application.Features.PublishedData.Queries.GetOfficialDocuments;
using ParkingTracker.Backend.Application.Features.PublishedData.Queries.GetParkingRules;
using ParkingTracker.Backend.Application.Features.PublishedData.Queries.GetReservedSpaces;
using ParkingTracker.Backend.Application.Features.PublishedData.Queries.GetWorks;
using ParkingTracker.Backend.Application.Features.PublishedData.Queries.GetZones;
using ParkingTracker.Backend.Application.Features.PublishedData.Services;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.FreshnessChecks;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.DatasetSnapshots.Aggregates;
using ParkingTracker.Domain.Features.PaidHours.ValueObjects;
using ParkingTracker.Domain.Features.Sectors.ValueObjects;
using ParkingTracker.Domain.Features.Shared.ValueObjects;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using ParkingTracker.Domain.Features.Zones.ValueObjects;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Mailles;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Surfaces;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Works;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Tests.Features.PublishedData;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests of the data query handlers with the reader and the areas replaced: the box reaches the reader and an invalid
///              box never does, the time filters of the phone decide which rules and works are answered (also across the Brussels
///              midnight), the card-form options are one per zone code, stale data is the stale error for every handler, and the
///              freshness report lists what each area publishes, missing sources included.
/// </summary>
public sealed class PublishedDataHandlerTests
{
	#region Static Instances
	/// <summary>
	/// The area codes of a box that touches Ixelles only.
	/// </summary>
	private static readonly string[] IxellesOnly = ["ixelles"];
	#endregion

	#region Fields
	/// <summary>
	/// The clock the handlers read.
	/// </summary>
	private readonly FakeTimeProvider clock = new(PublishedDataTestData.Now);

	/// <summary>
	/// The reader of published rows.
	/// </summary>
	private readonly IPublishedDataReader reader = Substitute.For<IPublishedDataReader>();

	/// <summary>
	/// The coverage areas.
	/// </summary>
	private readonly ICoverageAreaRepository areas = Substitute.For<ICoverageAreaRepository>();
	#endregion

	#region Box Query Tests
	/// <summary>
	/// Verifies that the box reaches the reader as parsed and that fresh rows are answered with the envelope.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task GetZones_WithAValidBox_ShouldReadTheBoxAndAnswerWithTheEnvelope()
	{
		var snapshot = DatasetSnapshotId.New();
		var zone = new ZoneSurface("Z", "Rue", "Straat", "Ixelles", 3, "A1", new SurfaceShape([]));
		GivenTouchedArea("ixelles", SourceKind.Zones, snapshot, PublishedDataTestData.Now.AddHours(-1));
		_ = reader.ReadZoneSurfacesAsync(Arg.Any<DataQuery>(), Arg.Any<CancellationToken>())
			.Returns(new PublishedRows<ZoneSurface>([zone], [PublishedDataTestData.ReadOf("ixelles", snapshot, PublishedDataTestData.Now.AddHours(-1))]));

		var result = await new GetZonesQueryHandler(reader, Composer()).Handle(new GetZonesQuery("4.34,50.84,4.36,50.86"), CancellationToken.None);

		result.IsSuccess.Should().BeTrue();
		result.Value.Rows.Should().Equal(zone);
		result.Value.Freshness.Should().OnlyContain(entry => entry.Status == FreshnessStatus.Fresh);
		result.Value.Freshness.Select(entry => (entry.Area.Value, entry.Source)).Should().Equal(("region", SourceKind.AreaOutlines), ("ixelles", SourceKind.Zones));
		await reader.Received(1).ReadTouchedAreasAsync(new GeoBox(50.84, 4.34, 50.86, 4.36), Arg.Any<CancellationToken>());
		await reader.Received(1).ReadZoneSurfacesAsync(
			Arg.Is<DataQuery>(query => query.Box == new GeoBox(50.84, 4.34, 50.86, 4.36) && query.Area == null && query.Areas!.Select(area => area.Value).SequenceEqual(IxellesOnly)),
			Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that an invalid box is a validation failure and the reader is not asked.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task GetZones_WithAnInvalidBox_ShouldFailWithoutReading()
	{
		var result = await new GetZonesQueryHandler(reader, Composer()).Handle(new GetZonesQuery("1,2,3,4"), CancellationToken.None);

		result.IsFailure.Should().BeTrue();
		result.ResultExceptionType.Should().Be(ResultExceptionType.ValidationError);
		await reader.DidNotReceiveWithAnyArgs().ReadZoneSurfacesAsync(default!, default);
	}

	/// <summary>
	/// Verifies that a box in an area without any published zone is the stale error, not an empty answer.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task GetZones_WithNothingPublished_ShouldBeTheStaleError()
	{
		_ = areas.ListAsync(Arg.Any<CancellationToken>()).Returns([]);
		_ = reader.ReadTouchedAreasAsync(Arg.Any<GeoBox>(), Arg.Any<CancellationToken>()).Returns(new TouchedAreas(null, []));
		_ = reader.ReadZoneSurfacesAsync(Arg.Any<DataQuery>(), Arg.Any<CancellationToken>()).Returns(new PublishedRows<ZoneSurface>([], []));

		var result = await new GetZonesQueryHandler(reader, Composer()).Handle(new GetZonesQuery("4.34,50.84,4.36,50.86"), CancellationToken.None);

		result.Error.Code.Should().Be(PublishedDataErrors.StaleCode);
		result.Error.Message.Should().Contain("AreaOutlines");
	}

	/// <summary>
	/// Verifies that the reader is asked for the zone cap and that a box over it is the box-too-large error, not truncated rows.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task GetZones_WhenTheBoxHoldsMoreThanTheCap_ShouldBeTheBoxTooLargeError()
	{
		var snapshot = DatasetSnapshotId.New();
		GivenTouchedArea("ixelles", SourceKind.Zones, snapshot, PublishedDataTestData.Now.AddHours(-1));
		_ = reader.ReadZoneSurfacesAsync(Arg.Any<DataQuery>(), Arg.Any<CancellationToken>())
			.Returns(new PublishedRows<ZoneSurface>([], [PublishedDataTestData.ReadOf("ixelles", snapshot, PublishedDataTestData.Now.AddHours(-1))], true));

		var result = await new GetZonesQueryHandler(reader, Composer()).Handle(new GetZonesQuery("4.34,50.84,4.36,50.86"), CancellationToken.None);

		result.IsFailure.Should().BeTrue();
		result.Error.Code.Should().Be(PublishedDataErrors.BoxTooLargeCode);
		result.Error.Message.Should().NotContain("4.34");
		await reader.Received(1).ReadZoneSurfacesAsync(Arg.Is<DataQuery>(query => query.RowLimit == RowCaps.Zones), Arg.Any<CancellationToken>());
		RowCaps.Zones.Should().Be(3000);
	}

	/// <summary>
	/// Verifies that every other box layer is capped at 5000 rows and refused above it.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task GetReservedSpaces_WhenTheBoxHoldsMoreThanTheCap_ShouldBeTheBoxTooLargeError()
	{
		var snapshot = DatasetSnapshotId.New();
		GivenTouchedArea("ixelles", SourceKind.Spaces, snapshot, PublishedDataTestData.Now.AddHours(-1));
		_ = reader.ReadReservedSpacesAsync(Arg.Any<DataQuery>(), Arg.Any<CancellationToken>())
			.Returns(new PublishedRows<ReservedSpace>([], [PublishedDataTestData.ReadOf("ixelles", snapshot, PublishedDataTestData.Now.AddHours(-1))], true));

		var result = await new GetReservedSpacesQueryHandler(reader, Composer()).Handle(new GetReservedSpacesQuery("4.34,50.84,4.36,50.86"), CancellationToken.None);

		result.Error.Code.Should().Be(PublishedDataErrors.BoxTooLargeCode);
		await reader.Received(1).ReadReservedSpacesAsync(Arg.Is<DataQuery>(query => query.RowLimit == RowCaps.Layer), Arg.Any<CancellationToken>());
		RowCaps.Layer.Should().Be(5000);
	}

	/// <summary>
	/// Verifies that a box outside the region touches no area and is answered with no rows, listing the outlines only.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task GetZones_WithABoxOutsideTheRegion_ShouldAnswerWithNoRowsAndTheOutlinesEntry()
	{
		var outlines = DatasetSnapshotId.New();
		var verifiedAt = PublishedDataTestData.Now.AddHours(-1);
		_ = areas.ListAsync(Arg.Any<CancellationToken>()).Returns([PublishedDataTestData.AreaPublishing("region", SourceKind.AreaOutlines, outlines, verifiedAt)]);
		_ = reader.ReadTouchedAreasAsync(Arg.Any<GeoBox>(), Arg.Any<CancellationToken>()).Returns(new TouchedAreas(PublishedDataTestData.ReadOf("region", outlines, verifiedAt), []));
		_ = reader.ReadZoneSurfacesAsync(Arg.Any<DataQuery>(), Arg.Any<CancellationToken>()).Returns(new PublishedRows<ZoneSurface>([], []));

		var result = await new GetZonesQueryHandler(reader, Composer()).Handle(new GetZonesQuery("4.34,50.84,4.36,50.86"), CancellationToken.None);

		result.IsSuccess.Should().BeTrue();
		result.Value.Rows.Should().BeEmpty();
		result.Value.Freshness.Should().ContainSingle().Which.Source.Should().Be(SourceKind.AreaOutlines);
	}

	/// <summary>
	/// Verifies that the maille box query reads the dataset of the region, without looking for the areas the box touches.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task GetMailles_ShouldReadTheRegionDatasetWithoutTouchedAreas()
	{
		var snapshot = DatasetSnapshotId.New();
		var verifiedAt = PublishedDataTestData.Now.AddHours(-1);
		GivenArea("region", SourceKind.Mailles, snapshot, verifiedAt);
		_ = reader.ReadSectorMaillesAsync(Arg.Any<DataQuery>(), Arg.Any<CancellationToken>()).Returns(new PublishedRows<SectorMaille>([], [PublishedDataTestData.ReadOf("region", snapshot, verifiedAt)]));

		var result = await new GetMaillesQueryHandler(reader, Composer()).Handle(new GetMaillesQuery("4.34,50.84,4.36,50.86"), CancellationToken.None);

		result.IsSuccess.Should().BeTrue();
		result.Value.Freshness.Should().ContainSingle().Which.Source.Should().Be(SourceKind.Mailles);
		await reader.Received(1).ReadSectorMaillesAsync(Arg.Is<DataQuery>(query => query.Area == AreaCode.Region && query.Areas == null && query.Box != null), Arg.Any<CancellationToken>());
		await reader.DidNotReceiveWithAnyArgs().ReadTouchedAreasAsync(default!, default);
	}
	#endregion

	#region Rule Tests
	/// <summary>
	/// Verifies that only the rule in force is answered when a zone has an old and a new rule, now and in the past.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task GetParkingRules_WithAnOldAndANewRule_ShouldAnswerTheOneInForceAtTheMoment()
	{
		GivenRules(Entry("A1", "old", null, "2026-11-01T00:00:00.000Z"), Entry("A1", "new", "2026-11-01T00:00:00.000Z", null), Entry("B2", "only", null, null));
		var handler = new GetParkingRulesQueryHandler(reader, Composer(), clock);

		var now = await handler.Handle(new GetParkingRulesQuery(null, null), CancellationToken.None);
		var past = await handler.Handle(new GetParkingRulesQuery(null, "2026-10-15T12:00:00Z"), CancellationToken.None);

		now.Value.Rows.Select(rule => (rule.Code, rule.Rule.Name)).Should().Equal(("A1", "new"), ("B2", "only"));
		past.Value.Rows.Select(rule => (rule.Code, rule.Rule.Name)).Should().Equal(("A1", "old"), ("B2", "only"));
		now.Value.At.Should().Be(PublishedDataTestData.Now);
		now.Value.At.Value.Offset.Should().Be(TimeSpan.FromHours(1), "December in Brussels is UTC+1");
	}

	/// <summary>
	/// Verifies that a code narrows the answer to its rule, and that an unknown code answers no rule, not an error.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task GetParkingRules_WithACode_ShouldAnswerOnlyThatCode()
	{
		GivenRules(Entry("A1", "a", null, null), Entry("B2", "b", null, null));
		var handler = new GetParkingRulesQueryHandler(reader, Composer(), clock);

		var known = await handler.Handle(new GetParkingRulesQuery("B2", null), CancellationToken.None);
		var unknown = await handler.Handle(new GetParkingRulesQuery("Z9", null), CancellationToken.None);

		known.Value.Rows.Should().ContainSingle().Which.Code.Should().Be("B2");
		unknown.IsSuccess.Should().BeTrue();
		unknown.Value.Rows.Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that the tag of a rules answer differs between two moments of the default time and between two codes.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task GetParkingRules_TagWithoutAMoment_ShouldFollowTheMinuteAndTheCode()
	{
		GivenRules(Entry("A1", "a", null, null));
		var handler = new GetParkingRulesQueryHandler(reader, Composer(), clock);

		var first = (await handler.Handle(new GetParkingRulesQuery(null, null), CancellationToken.None)).Value.EntityTag;
		var sameMinute = (await handler.Handle(new GetParkingRulesQuery(null, null), CancellationToken.None)).Value.EntityTag;
		var otherCode = (await handler.Handle(new GetParkingRulesQuery("A1", null), CancellationToken.None)).Value.EntityTag;
		clock.Advance(TimeSpan.FromMinutes(1));
		var nextMinute = (await handler.Handle(new GetParkingRulesQuery(null, null), CancellationToken.None)).Value.EntityTag;

		sameMinute.Should().Be(first);
		new[] { otherCode, nextMinute }.Should().NotContain(first).And.OnlyHaveUniqueItems();
	}

	/// <summary>
	/// Verifies that an explicit moment puts its exact instant in the tag: two moments of one minute give two tags, the same moment
	/// in another offset gives the same tag.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task GetParkingRules_TagWithAnExplicitMoment_ShouldFollowTheExactInstant()
	{
		GivenRules(Entry("A1", "a", null, null));
		var handler = new GetParkingRulesQueryHandler(reader, Composer(), clock);

		var first = (await handler.Handle(new GetParkingRulesQuery(null, "2026-10-15T12:00:05Z"), CancellationToken.None)).Value.EntityTag;
		var sameMinute = (await handler.Handle(new GetParkingRulesQuery(null, "2026-10-15T12:00:06Z"), CancellationToken.None)).Value.EntityTag;
		var sameInstant = (await handler.Handle(new GetParkingRulesQuery(null, "2026-10-15T14:00:05+02:00"), CancellationToken.None)).Value.EntityTag;

		sameMinute.Should().NotBe(first);
		sameInstant.Should().Be(first);
	}

	/// <summary>
	/// Verifies that a moment that cannot be read is a validation failure that does not repeat it, and that nothing is read.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task GetParkingRules_WithAMomentThatIsNotOne_ShouldFailWithoutReading()
	{
		var result = await new GetParkingRulesQueryHandler(reader, Composer(), clock).Handle(new GetParkingRulesQuery(null, "yesterday"), CancellationToken.None);

		result.IsFailure.Should().BeTrue();
		result.Error.Code.Should().Be(PublishedDataErrors.MomentInvalidCode);
		result.Error.Message.Should().NotContain("yesterday");
		await reader.DidNotReceiveWithAnyArgs().ReadParkingRulesAsync(default!, default);
	}

	/// <summary>
	/// Verifies that stale rules are the stale error.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task GetParkingRules_WithStaleRules_ShouldBeTheStaleError()
	{
		var snapshot = DatasetSnapshotId.New();
		var verifiedAt = PublishedDataTestData.Now.AddHours(-40);
		GivenArea("region", SourceKind.Rules, snapshot, verifiedAt);
		_ = reader.ReadParkingRulesAsync(Arg.Any<DataQuery>(), Arg.Any<CancellationToken>())
			.Returns(new PublishedRows<ParkingRuleEntry>([Entry("A1", "a", null, null)], [PublishedDataTestData.ReadOf("region", snapshot, verifiedAt)]));

		var result = await new GetParkingRulesQueryHandler(reader, Composer(), clock).Handle(new GetParkingRulesQuery(null, null), CancellationToken.None);

		result.Error.Code.Should().Be(PublishedDataErrors.StaleCode);
	}
	#endregion

	#region Works Tests
	/// <summary>
	/// Verifies that roadworks are compared by the Brussels date, so one that starts on the 2nd is running just after midnight in
	/// Brussels although it is still the 1st in UTC; and that events follow their instants.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task GetWorks_AroundBrusselsMidnight_ShouldCompareRoadworksByTheBrusselsDate()
	{
		var snapshot = DatasetSnapshotId.New();
		GivenArea("region", SourceKind.Works, snapshot, PublishedDataTestData.Now.AddMinutes(-30));
		var starting = Work(WorkKind.Works, "starts the 2nd", "2026-12-02", "2026-12-10");
		var ended = Work(WorkKind.Works, "ended the 1st", "2026-11-20", "2026-12-01");
		var runningEvent = Work(WorkKind.Event, "event", "2026-12-01T00:00:00.000Z", "2026-12-05T00:00:00.000Z");
		var endedEvent = Work(WorkKind.Event, "ended event", "2026-11-01T00:00:00.000Z", "2026-11-02T00:00:00.000Z");
		_ = reader.ReadWorksAsync(Arg.Any<DataQuery>(), Arg.Any<CancellationToken>())
			.Returns(new PublishedRows<WorkEntry>([starting, ended, runningEvent, endedEvent], [PublishedDataTestData.ReadOf("region", snapshot, PublishedDataTestData.Now.AddMinutes(-30))]));
		var handler = new GetWorksQueryHandler(reader, Composer(), clock);
		var justAfterBrusselsMidnight = new DateTimeOffset(2026, 12, 1, 23, 30, 0, TimeSpan.Zero);

		var result = await handler.Handle(new GetWorksQuery("4.34,50.84,4.36,50.86", justAfterBrusselsMidnight.ToString("O", CultureInfo.InvariantCulture)), CancellationToken.None);

		result.IsSuccess.Should().BeTrue();
		result.Value.Rows.Select(item => item.Title).Should().Equal("starts the 2nd", "event");
		result.Value.At.Should().Be(justAfterBrusselsMidnight);
	}

	/// <summary>
	/// Verifies that an invalid box is refused before the works are read.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task GetWorks_WithAnInvalidBox_ShouldFailWithoutReading()
	{
		var result = await new GetWorksQueryHandler(reader, Composer(), clock).Handle(new GetWorksQuery(null, null), CancellationToken.None);

		result.IsFailure.Should().BeTrue();
		await reader.DidNotReceiveWithAnyArgs().ReadWorksAsync(default!, default);
	}

	/// <summary>
	/// Verifies that roadworks are stale after three hours, where the daily sources last 36.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task GetWorks_VerifiedFourHoursAgo_ShouldBeTheStaleError()
	{
		var snapshot = DatasetSnapshotId.New();
		var verifiedAt = PublishedDataTestData.Now.AddHours(-4);
		GivenArea("region", SourceKind.Works, snapshot, verifiedAt);
		_ = reader.ReadWorksAsync(Arg.Any<DataQuery>(), Arg.Any<CancellationToken>()).Returns(new PublishedRows<WorkEntry>([], [PublishedDataTestData.ReadOf("region", snapshot, verifiedAt)]));

		var result = await new GetWorksQueryHandler(reader, Composer(), clock).Handle(new GetWorksQuery("4.34,50.84,4.36,50.86", null), CancellationToken.None);

		result.Error.Code.Should().Be(PublishedDataErrors.StaleCode);
	}
	#endregion

	#region Option And Document Tests
	/// <summary>
	/// Verifies that the options are one per zone code, ordered, with the first name that is not empty, and that the read is
	/// the dataset of the region, whose mailles cross the borders of the municipalities.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task GetMailleOptions_ShouldGiveOneOptionPerZoneCodeFromTheRegionDataset()
	{
		var snapshot = DatasetSnapshotId.New();
		var verifiedAt = PublishedDataTestData.Now.AddHours(-1);
		GivenArea("region", SourceKind.Mailles, snapshot, verifiedAt);
		var shape = new SurfaceShape([]);
		_ = reader.ReadSectorMaillesAsync(Arg.Any<DataQuery>(), Arg.Any<CancellationToken>()).Returns(new PublishedRows<SectorMaille>(
			[new SectorMaille("B2", null, shape), new SectorMaille("A1", "Maille A", shape), new SectorMaille("B2", "Maille B", shape), new SectorMaille("A1", "Other", shape)],
			[PublishedDataTestData.ReadOf("region", snapshot, verifiedAt)]));

		var result = await new GetMailleOptionsQueryHandler(reader, Composer()).Handle(new GetMailleOptionsQuery("ixelles"), CancellationToken.None);

		result.Value.Rows.Should().Equal(new MailleOption("A1", "Maille A"), new MailleOption("B2", "Maille B"));
		await reader.Received(1).ReadSectorMaillesAsync(Arg.Is<DataQuery>(query => query.Area == AreaCode.Region && query.Box == null), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a municipality code that is not a code is a validation failure.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task GetMailleOptions_WithABadCode_ShouldFailWithoutReading()
	{
		var result = await new GetMailleOptionsQueryHandler(reader, Composer()).Handle(new GetMailleOptionsQuery("Bad Code"), CancellationToken.None);

		result.ResultExceptionType.Should().Be(ResultExceptionType.ValidationError);
		await reader.DidNotReceiveWithAnyArgs().ReadSectorMaillesAsync(default!, default);
	}

	/// <summary>
	/// Verifies that the City documents are answered while checked within seven hours, and refused after.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task GetOfficialDocuments_ShouldFollowTheSevenHourLimit()
	{
		var snapshot = DatasetSnapshotId.New();
		var fingerprint = new SourceFingerprint("https://example.test/a.pdf", "\"e\"", 10, null, new string('a', 64));
		var recent = PublishedDataTestData.Now.AddHours(-6);
		var old = PublishedDataTestData.Now.AddHours(-8);
		GivenArea("bruxelles", SourceKind.CityDocuments, snapshot, recent);
		_ = reader.ReadOfficialDocumentsAsync(Arg.Any<DataQuery>(), Arg.Any<CancellationToken>()).Returns(new PublishedRows<SourceFingerprint>([fingerprint], [PublishedDataTestData.ReadOf("bruxelles", snapshot, recent)]));
		var handler = new GetOfficialDocumentsQueryHandler(reader, Composer());

		var fresh = await handler.Handle(new GetOfficialDocumentsQuery(), CancellationToken.None);
		GivenArea("bruxelles", SourceKind.CityDocuments, snapshot, old);
		_ = reader.ReadOfficialDocumentsAsync(Arg.Any<DataQuery>(), Arg.Any<CancellationToken>()).Returns(new PublishedRows<SourceFingerprint>([fingerprint], [PublishedDataTestData.ReadOf("bruxelles", snapshot, old)]));
		var stale = await handler.Handle(new GetOfficialDocumentsQuery(), CancellationToken.None);

		fresh.Value.Rows.Should().Equal(fingerprint);
		stale.Error.Code.Should().Be(PublishedDataErrors.StaleCode);
	}
	#endregion

	#region Freshness Report Tests
	/// <summary>
	/// Verifies that the report lists the sources each area publishes with the status of each, missing ones included, and answers
	/// although data is stale.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task GetFreshness_ShouldListEverySourceOfEveryAreaWithItsStatus()
	{
		var snapshot = DatasetSnapshotId.New();
		var city = PublishedDataTestData.AreaPublishing("bruxelles", SourceKind.Zones, snapshot, PublishedDataTestData.Now.AddHours(-50));
		var region = PublishedDataTestData.AreaPublishing("region", SourceKind.Works, snapshot, PublishedDataTestData.Now.AddHours(-1));
		_ = areas.ListAsync(Arg.Any<CancellationToken>()).Returns([city, region]);

		var result = await new GetFreshnessQueryHandler(areas, clock).Handle(new GetFreshnessQuery(), CancellationToken.None);

		result.IsSuccess.Should().BeTrue();
		var entries = result.Value;
		entries.Select(entry => entry.Area.Value).Distinct(StringComparer.Ordinal).Should().Equal("bruxelles", "region");
		StatusOf(entries, "bruxelles", SourceKind.Zones).Status.Should().Be(FreshnessStatus.Stale);
		StatusOf(entries, "bruxelles", SourceKind.CityDocuments).Status.Should().Be(FreshnessStatus.Missing);
		StatusOf(entries, "bruxelles", SourceKind.CityDocuments).VerifiedAtUtc.Should().BeNull();
		StatusOf(entries, "region", SourceKind.Works).Status.Should().Be(FreshnessStatus.Fresh);
		entries.Should().OnlyHaveUniqueItems();
		entries.Where(entry => string.Equals(entry.Area.Value, "region", StringComparison.Ordinal)).Select(entry => entry.Source).Should().Contain([SourceKind.Rules, SourceKind.CarParks, SourceKind.Chargers, SourceKind.Works]);
	}

	/// <summary>
	/// Verifies that a server without areas reports nothing.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task GetFreshness_WithoutAreas_ShouldBeEmpty()
	{
		_ = areas.ListAsync(Arg.Any<CancellationToken>()).Returns([]);

		var result = await new GetFreshnessQueryHandler(areas, clock).Handle(new GetFreshnessQuery(), CancellationToken.None);

		result.Value.Should().BeEmpty();
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Finds the entry of a source of an area.
	/// </summary>
	/// <param name="entries">The entries of the report.</param>
	/// <param name="area">The area code.</param>
	/// <param name="source">The source.</param>
	/// <returns>The only entry that matches.</returns>
	private static FreshnessEntry StatusOf(IReadOnlyList<FreshnessEntry> entries, string area, SourceKind source)
	{
		return entries.Single(entry => string.Equals(entry.Area.Value, area, StringComparison.Ordinal) && entry.Source == source);
	}

	/// <summary>
	/// Builds the composer over the replaced areas.
	/// </summary>
	/// <returns>The composer.</returns>
	private PublishedDataComposer Composer() => new(areas, clock);

	/// <summary>
	/// Makes the repository list a municipality that published a source and the region that published fresh outlines, and the reader
	/// say that a box touches that municipality only.
	/// </summary>
	/// <param name="code">The area code of the municipality.</param>
	/// <param name="source">The source it published.</param>
	/// <param name="snapshot">The snapshot it published.</param>
	/// <param name="verifiedAt">When its dataset was verified.</param>
	private void GivenTouchedArea(string code, SourceKind source, DatasetSnapshotId snapshot, DateTimeOffset verifiedAt)
	{
		var outlines = DatasetSnapshotId.New();
		var outlinesVerifiedAt = PublishedDataTestData.Now.AddHours(-1);
		_ = areas.ListAsync(Arg.Any<CancellationToken>()).Returns([
			PublishedDataTestData.AreaPublishing(code, source, snapshot, verifiedAt),
			PublishedDataTestData.AreaPublishing("region", SourceKind.AreaOutlines, outlines, outlinesVerifiedAt),
		]);
		_ = reader.ReadTouchedAreasAsync(Arg.Any<GeoBox>(), Arg.Any<CancellationToken>())
			.Returns(new TouchedAreas(PublishedDataTestData.ReadOf("region", outlines, outlinesVerifiedAt), [AreaCode.Create(code).Value]));
	}

	/// <summary>
	/// Makes the repository list one area that published a source.
	/// </summary>
	/// <param name="code">The area code.</param>
	/// <param name="source">The source.</param>
	/// <param name="snapshot">The snapshot.</param>
	/// <param name="verifiedAt">When it was verified.</param>
	private void GivenArea(string code, SourceKind source, DatasetSnapshotId snapshot, DateTimeOffset verifiedAt)
	{
		_ = areas.ListAsync(Arg.Any<CancellationToken>()).Returns([PublishedDataTestData.AreaPublishing(code, source, snapshot, verifiedAt)]);
	}

	/// <summary>
	/// Makes the reader return rules from a fresh region dataset.
	/// </summary>
	/// <param name="entries">The stored rules.</param>
	private void GivenRules(params ParkingRuleEntry[] entries)
	{
		var snapshot = DatasetSnapshotId.New();
		var verifiedAt = PublishedDataTestData.Now.AddHours(-1);
		GivenArea("region", SourceKind.Rules, snapshot, verifiedAt);
		_ = reader.ReadParkingRulesAsync(Arg.Any<DataQuery>(), Arg.Any<CancellationToken>())
			.Returns(new PublishedRows<ParkingRuleEntry>(entries, [PublishedDataTestData.ReadOf("region", snapshot, verifiedAt)]));
	}

	/// <summary>
	/// Makes a stored rule.
	/// </summary>
	/// <param name="code">The zone code.</param>
	/// <param name="name">The name of the rule, to tell rules of one code apart.</param>
	/// <param name="activeFrom">The text of when it becomes active.</param>
	/// <param name="disabledOn">The text of when it is disabled.</param>
	/// <returns>The entry.</returns>
	private static ParkingRuleEntry Entry(string code, string name, string? activeFrom, string? disabledOn)
	{
		var rule = new ParkingRule(ZoneType.Payable, name, new HashSet<DayOfWeek> { DayOfWeek.Monday }, "09:00", "18:00", false, 2.5m, null, null, null);
		return new ParkingRuleEntry(code, rule, activeFrom, disabledOn);
	}

	/// <summary>
	/// Makes a stored roadwork or event at a point.
	/// </summary>
	/// <param name="kind">Roadwork or event.</param>
	/// <param name="title">The title.</param>
	/// <param name="startsAt">The text of when it starts.</param>
	/// <param name="endsAt">The text of when it ends.</param>
	/// <returns>The entry.</returns>
	private static WorkEntry Work(WorkKind kind, string title, string startsAt, string endsAt)
	{
		return new WorkEntry(new WorkItem(kind, [new GeoPoint(50.85, 4.35)], null, title, "Rue 1", null), startsAt, endsAt);
	}
	#endregion
}
