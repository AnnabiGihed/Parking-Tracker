using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using ParkingTracker.Backend.Application.Features.CoverageAreas.Abstractions;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Models;
using ParkingTracker.Backend.Application.Features.PublishedData.Errors;
using ParkingTracker.Backend.Application.Features.PublishedData.Services;
using ParkingTracker.Domain.Features.CoverageAreas.Aggregates;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.FreshnessChecks;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Refresh;
using ParkingTracker.Domain.Features.DatasetSnapshots.Aggregates;

namespace ParkingTracker.Backend.Application.Tests.Features.PublishedData;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests of <see cref="PublishedDataComposer"/> (architecture 3.3, 5.3): fresh data is answered with its freshness
///              envelope and a strong tag; stale, failing and missing data, including an empty read and an area that is not known any
///              more, are the stale error; the map layers use their seven days; and the tag follows the snapshots, the verification and
///              the variant.
/// </summary>
public sealed class PublishedDataComposerTests
{
	#region Fields
	/// <summary>
	/// The clock the freshness is measured at.
	/// </summary>
	private readonly FakeTimeProvider clock = new(PublishedDataTestData.Now);

	/// <summary>
	/// The coverage areas the composer reads.
	/// </summary>
	private readonly ICoverageAreaRepository areas = Substitute.For<ICoverageAreaRepository>();
	#endregion

	#region Fresh Tests
	/// <summary>
	/// Verifies that a fresh dataset is answered with the rows, one fresh envelope entry and a quoted 128-bit tag.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Compose_FreshDataset_ShouldAnswerWithRowsEnvelopeAndStrongTag()
	{
		var snapshot = DatasetSnapshotId.New();
		var verifiedAt = PublishedDataTestData.Now.AddHours(-2);
		Given(PublishedDataTestData.AreaPublishing("ixelles", SourceKind.Zones, snapshot, verifiedAt));

		var result = await Composer().ComposeAsync(SourceKind.Zones, [PublishedDataTestData.ReadOf("ixelles", snapshot, verifiedAt)], ["row"], "box", null, CancellationToken.None);

		result.IsSuccess.Should().BeTrue();
		result.Value.Rows.Should().Equal("row");
		var entry = result.Value.Freshness.Should().ContainSingle().Which;
		entry.Area.Value.Should().Be("ixelles");
		entry.Source.Should().Be(SourceKind.Zones);
		entry.VerifiedAtUtc.Should().Be(verifiedAt.UtcDateTime);
		entry.Status.Should().Be(FreshnessStatus.Fresh);
		result.Value.EntityTag.Should().MatchRegex("^\"[0-9a-f]{32}\"$");
		result.Value.At.Should().BeNull();
	}

	/// <summary>
	/// Verifies that the map layers stay fresh for seven days while a daily source is stale after 36 hours.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Compose_FiveDayOldDataset_ShouldBeFreshForACarParkAndStaleForAZone()
	{
		var snapshot = DatasetSnapshotId.New();
		var verifiedAt = PublishedDataTestData.Now.AddDays(-5);
		Given(PublishedDataTestData.AreaPublishing("region", SourceKind.CarParks, snapshot, verifiedAt), PublishedDataTestData.AreaPublishing("ixelles", SourceKind.Zones, snapshot, verifiedAt));

		var carParks = await Composer().ComposeAsync(SourceKind.CarParks, [PublishedDataTestData.ReadOf("region", snapshot, verifiedAt)], Array.Empty<string>(), string.Empty, null, CancellationToken.None);
		var zones = await Composer().ComposeAsync(SourceKind.Zones, [PublishedDataTestData.ReadOf("ixelles", snapshot, verifiedAt)], Array.Empty<string>(), string.Empty, null, CancellationToken.None);

		carParks.IsSuccess.Should().BeTrue();
		zones.IsFailure.Should().BeTrue();
	}

	/// <summary>
	/// Verifies that the moment of a time-filtered query is returned with the answer.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Compose_WithAMoment_ShouldReturnItWithTheAnswer()
	{
		var snapshot = DatasetSnapshotId.New();
		Given(PublishedDataTestData.AreaPublishing("region", SourceKind.Rules, snapshot, PublishedDataTestData.Now));
		var at = PublishedDataTestData.Now.ToOffset(TimeSpan.FromHours(1));

		var result = await Composer().ComposeAsync(SourceKind.Rules, [PublishedDataTestData.ReadOf("region", snapshot, PublishedDataTestData.Now)], Array.Empty<string>(), string.Empty, at, CancellationToken.None);

		result.Value.At.Should().Be(at);
	}
	#endregion

	#region Refused Tests
	/// <summary>
	/// Verifies that a dataset older than its maximum age is refused as stale, naming the area and the source.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Compose_StaleDataset_ShouldBeTheStaleError()
	{
		var snapshot = DatasetSnapshotId.New();
		var verifiedAt = PublishedDataTestData.Now.AddHours(-37);
		Given(PublishedDataTestData.AreaPublishing("ixelles", SourceKind.Zones, snapshot, verifiedAt));

		var result = await Composer().ComposeAsync(SourceKind.Zones, [PublishedDataTestData.ReadOf("ixelles", snapshot, verifiedAt)], ["row"], string.Empty, null, CancellationToken.None);

		result.IsFailure.Should().BeTrue();
		result.Error.Code.Should().Be(PublishedDataErrors.StaleCode).And.Be("parking-data-stale");
		result.Error.Message.Should().Contain("ixelles").And.Contain("Zones").And.Contain("Stale");
	}

	/// <summary>
	/// Verifies that a dataset whose last refresh failed after its verification is refused as failing.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Compose_FailingDataset_ShouldBeTheStaleErrorNamingTheFailure()
	{
		var snapshot = DatasetSnapshotId.New();
		var verifiedAt = PublishedDataTestData.Now.AddHours(-40);
		var area = PublishedDataTestData.AreaPublishing("ixelles", SourceKind.Zones, snapshot, verifiedAt);
		area.RecordRefreshFailure(SourceKind.Zones, FailureCode.SourceMissing, PublishedDataTestData.Now.AddHours(-1));
		Given(area);

		var result = await Composer().ComposeAsync(SourceKind.Zones, [PublishedDataTestData.ReadOf("ixelles", snapshot, verifiedAt)], ["row"], string.Empty, null, CancellationToken.None);

		result.Error.Code.Should().Be(PublishedDataErrors.StaleCode);
		result.Error.Message.Should().Contain("Failing");
	}

	/// <summary>
	/// Verifies that a read that found no published dataset is missing data and not an empty answer, without asking the areas.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Compose_NothingPublished_ShouldBeTheStaleError()
	{
		var result = await Composer().ComposeAsync(SourceKind.Zones, [], Array.Empty<string>(), string.Empty, null, CancellationToken.None);

		result.IsFailure.Should().BeTrue();
		result.Error.Code.Should().Be(PublishedDataErrors.StaleCode);
		result.Error.Message.Should().Contain("Zones");
		await areas.DidNotReceive().ListAsync(Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a dataset whose area is not known is missing.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Compose_DatasetOfAnUnknownArea_ShouldBeTheStaleErrorAsMissing()
	{
		Given();

		var result = await Composer().ComposeAsync(SourceKind.Zones, [PublishedDataTestData.ReadOf("ixelles", DatasetSnapshotId.New(), PublishedDataTestData.Now)], ["row"], string.Empty, null, CancellationToken.None);

		result.Error.Message.Should().Contain("Missing");
	}

	/// <summary>
	/// Verifies that one stale area among fresh ones refuses the whole answer and only that area is named.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Compose_OneStaleAreaAmongFreshOnes_ShouldRefuseTheWholeAnswer()
	{
		var fresh = DatasetSnapshotId.New();
		var old = DatasetSnapshotId.New();
		Given(
			PublishedDataTestData.AreaPublishing("bruxelles", SourceKind.Zones, fresh, PublishedDataTestData.Now.AddHours(-1)),
			PublishedDataTestData.AreaPublishing("ixelles", SourceKind.Zones, old, PublishedDataTestData.Now.AddHours(-50)));

		var result = await Composer().ComposeAsync(
			SourceKind.Zones,
			[PublishedDataTestData.ReadOf("bruxelles", fresh, PublishedDataTestData.Now.AddHours(-1)), PublishedDataTestData.ReadOf("ixelles", old, PublishedDataTestData.Now.AddHours(-50))],
			["row"],
			string.Empty,
			null,
			CancellationToken.None);

		result.IsFailure.Should().BeTrue();
		result.Error.Message.Should().Contain("ixelles").And.NotContain("bruxelles");
	}
	#endregion

	#region Municipal Box Tests
	/// <summary>
	/// Verifies that fresh outlines and fresh datasets of every touched area are answered with the outlines first in the envelope.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ComposeForAreas_EveryTouchedAreaFresh_ShouldAnswerWithTheOutlinesAndTheAreas()
	{
		var world = Municipal(("ixelles", -1), ("bruxelles", -2));

		var result = await Composer().ComposeForAreasAsync(SourceKind.Zones, world.Touched, world.Read, ["row"], "box", CancellationToken.None);

		result.IsSuccess.Should().BeTrue();
		result.Value.Rows.Should().Equal("row");
		result.Value.Freshness.Select(entry => (entry.Area.Value, entry.Source)).Should().Equal(("region", SourceKind.AreaOutlines), ("ixelles", SourceKind.Zones), ("bruxelles", SourceKind.Zones));
	}

	/// <summary>
	/// Verifies that outlines that were never published are the stale error before any area is looked at.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ComposeForAreas_WithoutOutlines_ShouldBeTheStaleError()
	{
		var result = await Composer().ComposeForAreasAsync(SourceKind.Zones, new TouchedAreas(null, []), [], ["row"], "box", CancellationToken.None);

		result.Error.Code.Should().Be(PublishedDataErrors.StaleCode);
		result.Error.Message.Should().Contain("AreaOutlines");
		await areas.DidNotReceive().ListAsync(Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that outlines older than seven days make every municipal box answer stale, and that five days are still fresh.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ComposeForAreas_StaleOutlines_ShouldBeTheStaleErrorAndFiveDaysAreFresh()
	{
		var stale = MunicipalWith(TimeSpan.FromDays(8), ("ixelles", -1));
		var refused = await Composer().ComposeForAreasAsync(SourceKind.Zones, stale.Touched, stale.Read, ["row"], "box", CancellationToken.None);
		var fresh = MunicipalWith(TimeSpan.FromDays(5), ("ixelles", -1));
		var answered = await Composer().ComposeForAreasAsync(SourceKind.Zones, fresh.Touched, fresh.Read, ["row"], "box", CancellationToken.None);

		refused.Error.Message.Should().Contain("region AreaOutlines Stale");
		answered.IsSuccess.Should().BeTrue();
	}

	/// <summary>
	/// Verifies that a box that touches no area is answered with no rows and the outlines entry only.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ComposeForAreas_BoxOutsideTheRegion_ShouldAnswerWithNoRows()
	{
		var world = Municipal();

		var result = await Composer().ComposeForAreasAsync(SourceKind.Zones, world.Touched, [], ["row"], "box", CancellationToken.None);

		result.IsSuccess.Should().BeTrue();
		result.Value.Rows.Should().BeEmpty();
		result.Value.Freshness.Should().ContainSingle().Which.Source.Should().Be(SourceKind.AreaOutlines);
	}

	/// <summary>
	/// Verifies that a touched area that never published the source is a missing entry and the stale error naming it.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ComposeForAreas_TouchedAreaWithoutDataset_ShouldBeTheStaleErrorAsMissing()
	{
		var world = Municipal(("ixelles", -1));
		var touched = world.Touched with { Areas = [AreaCode.Create("ixelles").Value, AreaCode.Create("uccle").Value] };

		var result = await Composer().ComposeForAreasAsync(SourceKind.Zones, touched, world.Read, ["row"], "box", CancellationToken.None);

		result.Error.Message.Should().Contain("uccle Zones Missing").And.NotContain("ixelles Zones");
	}

	/// <summary>
	/// Verifies that a stale area the box does not touch is ignored, and a stale touched area refuses the answer.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ComposeForAreas_StaleAreaNotTouched_ShouldBeIgnored()
	{
		var untouched = Municipal(("ixelles", -1), ("uccle", -50));
		var touchedOnlyIxelles = untouched.Touched with { Areas = [AreaCode.Create("ixelles").Value] };
		var answered = await Composer().ComposeForAreasAsync(SourceKind.Zones, touchedOnlyIxelles, untouched.Read.Where(read => read.Area == touchedOnlyIxelles.Areas[0]).ToList(), ["row"], "box", CancellationToken.None);
		var touchedStale = Municipal(("ixelles", -50));
		var refused = await Composer().ComposeForAreasAsync(SourceKind.Zones, touchedStale.Touched, touchedStale.Read, ["row"], "box", CancellationToken.None);

		answered.IsSuccess.Should().BeTrue();
		refused.Error.Message.Should().Contain("ixelles Zones Stale");
	}

	/// <summary>
	/// Verifies that the outlines are part of the entity tag.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ComposeForAreas_Tag_ShouldFollowTheOutlinesSnapshot()
	{
		var world = Municipal(("ixelles", -1));
		var otherOutlines = world.Touched with { Outlines = PublishedDataTestData.ReadOf("region", DatasetSnapshotId.New(), PublishedDataTestData.Now.AddHours(-1)) };

		var first = await Composer().ComposeForAreasAsync(SourceKind.Zones, world.Touched, world.Read, ["row"], "box", CancellationToken.None);
		var second = await Composer().ComposeForAreasAsync(SourceKind.Zones, world.Touched, world.Read, ["row"], "box", CancellationToken.None);
		var changed = await Composer().ComposeForAreasAsync(SourceKind.Zones, otherOutlines, world.Read, ["row"], "box", CancellationToken.None);

		second.Value.EntityTag.Should().Be(first.Value.EntityTag);
		changed.Value.EntityTag.Should().NotBe(first.Value.EntityTag);
	}
	#endregion

	#region Tag Tests
	/// <summary>
	/// Verifies that the tag is the same for the same snapshots and variant, and differs when the snapshot, the verification or the
	/// variant differ.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Compose_Tag_ShouldFollowTheSnapshotTheVerificationAndTheVariant()
	{
		var snapshot = DatasetSnapshotId.New();
		var verifiedAt = PublishedDataTestData.Now.AddHours(-2);
		Given(PublishedDataTestData.AreaPublishing("ixelles", SourceKind.Zones, snapshot, verifiedAt));
		var composer = Composer();

		var same = await TagAsync(composer, snapshot, verifiedAt, "box");
		var again = await TagAsync(composer, snapshot, verifiedAt, "box");
		var otherVariant = await TagAsync(composer, snapshot, verifiedAt, "other box");
		var otherSnapshot = await TagAsync(composer, DatasetSnapshotId.New(), verifiedAt, "box");
		var otherVerification = await TagAsync(composer, snapshot, verifiedAt.AddMinutes(1), "box");

		again.Should().Be(same);
		new[] { otherVariant, otherSnapshot, otherVerification }.Should().NotContain(same).And.OnlyHaveUniqueItems();
	}
	#endregion

	#region Guard Tests
	/// <summary>
	/// Verifies that missing arguments are rejected.
	/// </summary>
	[Fact]
	public void Constructor_WithoutPorts_ShouldThrow()
	{
		var withoutAreas = () => new PublishedDataComposer(null!, clock); // null on purpose: proves the guard clause rejects it
		var withoutClock = () => new PublishedDataComposer(areas, null!); // null on purpose: proves the guard clause rejects it

		withoutAreas.Should().Throw<ArgumentNullException>();
		withoutClock.Should().Throw<ArgumentNullException>();
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Builds the composer under test.
	/// </summary>
	/// <returns>The composer.</returns>
	private PublishedDataComposer Composer() => new(areas, clock);

	/// <summary>
	/// Makes the region publish outlines and each given municipality publish zones, lists them all as the known areas, and describes
	/// what a read of a box touching all the municipalities returns.
	/// </summary>
	/// <param name="municipalities">The municipalities and the hours (negative) before now their zones were verified.</param>
	/// <returns>The touched areas, and the datasets the read found.</returns>
	private (TouchedAreas Touched, List<PublishedSource> Read) Municipal(params (string Code, int Hours)[] municipalities) => MunicipalWith(TimeSpan.FromHours(1), municipalities);

	/// <summary>
	/// Makes the region publish outlines of a given age and each given municipality publish zones, as <see cref="Municipal"/> does.
	/// </summary>
	/// <param name="outlinesAge">How old the outlines are.</param>
	/// <param name="municipalities">The municipalities and the hours (negative) before now their zones were verified.</param>
	/// <returns>The touched areas, and the datasets the read found.</returns>
	private (TouchedAreas Touched, List<PublishedSource> Read) MunicipalWith(TimeSpan outlinesAge, params (string Code, int Hours)[] municipalities)
	{
		var outlinesSnapshot = DatasetSnapshotId.New();
		var outlinesVerifiedAt = PublishedDataTestData.Now - outlinesAge;
		var known = new List<CoverageArea> { PublishedDataTestData.AreaPublishing("region", SourceKind.AreaOutlines, outlinesSnapshot, outlinesVerifiedAt) };
		var read = new List<PublishedSource>();
		foreach (var (code, hours) in municipalities)
		{
			var snapshot = DatasetSnapshotId.New();
			var verifiedAt = PublishedDataTestData.Now.AddHours(hours);
			known.Add(PublishedDataTestData.AreaPublishing(code, SourceKind.Zones, snapshot, verifiedAt));
			read.Add(PublishedDataTestData.ReadOf(code, snapshot, verifiedAt));
		}

		Given([.. known]);
		var touched = new TouchedAreas(PublishedDataTestData.ReadOf("region", outlinesSnapshot, outlinesVerifiedAt), [.. municipalities.Select(municipality => AreaCode.Create(municipality.Code).Value)]);
		return (touched, read);
	}

	/// <summary>
	/// Makes the repository list the given areas.
	/// </summary>
	/// <param name="known">The areas.</param>
	private void Given(params CoverageArea[] known)
	{
		_ = areas.ListAsync(Arg.Any<CancellationToken>()).Returns(known);
	}

	/// <summary>
	/// Composes an answer and returns its tag.
	/// </summary>
	/// <param name="composer">The composer.</param>
	/// <param name="snapshot">The snapshot read.</param>
	/// <param name="verifiedAt">The moment the read says the dataset was verified.</param>
	/// <param name="variant">The variant of the query.</param>
	/// <returns>The tag.</returns>
	private static async Task<string> TagAsync(PublishedDataComposer composer, DatasetSnapshotId snapshot, DateTimeOffset verifiedAt, string variant)
	{
		var result = await composer.ComposeAsync(SourceKind.Zones, [PublishedDataTestData.ReadOf("ixelles", snapshot, verifiedAt)], Array.Empty<string>(), variant, null, CancellationToken.None).ConfigureAwait(false);
		return result.Value.EntityTag;
	}
	#endregion
}
