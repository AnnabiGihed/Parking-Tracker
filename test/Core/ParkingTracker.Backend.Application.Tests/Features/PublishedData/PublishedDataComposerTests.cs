using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using ParkingTracker.Backend.Application.Features.CoverageAreas.Abstractions;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Models;
using ParkingTracker.Backend.Application.Features.PublishedData.Errors;
using ParkingTracker.Backend.Application.Features.PublishedData.Services;
using ParkingTracker.Domain.Features.CoverageAreas.Aggregates;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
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
