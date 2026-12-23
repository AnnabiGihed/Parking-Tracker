using Microsoft.Extensions.Time.Testing;
using ParkingTracker.Domain.Features.CoverageAreas.Aggregates;
using ParkingTracker.Domain.Features.CoverageAreas.Errors;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.FreshnessChecks;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Refresh;
using ParkingTracker.Domain.Features.DatasetSnapshots.Aggregates;

namespace ParkingTracker.Domain.Tests.Features.CoverageAreas.Aggregates;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="CoverageArea.GetFreshness"/> and <see cref="FreshnessPolicy"/>: each maximum age holds up
///              to its limit and not one tick beyond, a failure after the verification turns stale into failing, a missing source
///              stays missing, and a policy that lacks a source is refused.
/// </summary>
public sealed class CoverageAreaFreshnessTests
{
	#region Static Instances
	/// <summary>
	/// The moment the datasets are verified.
	/// </summary>
	private static readonly DateTimeOffset Verified = new(2026, 12, 1, 3, 0, 0, TimeSpan.Zero);
	#endregion

	#region Limit Tests
	/// <summary>
	/// Verifies that a dataset is fresh at exactly its maximum age and stale one tick later, for every kind of maximum age.
	/// </summary>
	/// <param name="source">The source.</param>
	/// <param name="maximumAgeHours">The maximum age of the source, in hours.</param>
	[Theory]
	[InlineData(SourceKind.Zones, 36)]
	[InlineData(SourceKind.Rules, 36)]
	[InlineData(SourceKind.Works, 3)]
	[InlineData(SourceKind.CityDocuments, 45 * 24)]
	[InlineData(SourceKind.CarParks, 7 * 24)]
	[InlineData(SourceKind.Chargers, 7 * 24)]
	[InlineData(SourceKind.AreaOutlines, 7 * 24)]
	public void GetFreshness_AtAndBeyondMaximumAge_ShouldTurnStale(SourceKind source, int maximumAgeHours)
	{
		var area = AreaPublishing(source);
		var clock = new FakeTimeProvider(Verified);

		clock.Advance(TimeSpan.FromHours(maximumAgeHours));
		var atLimit = area.GetFreshness(source, clock.GetUtcNow(), FreshnessPolicy.Default);
		clock.Advance(TimeSpan.FromTicks(1));
		var beyond = area.GetFreshness(source, clock.GetUtcNow(), FreshnessPolicy.Default);

		atLimit.Should().Be(Freshness.Fresh(TimeSpan.FromHours(maximumAgeHours)));
		atLimit.IsServable.Should().BeTrue();
		beyond.Status.Should().Be(FreshnessStatus.Stale);
		beyond.Age.Should().Be(TimeSpan.FromHours(maximumAgeHours) + TimeSpan.FromTicks(1));
		beyond.IsServable.Should().BeFalse();
	}

	/// <summary>
	/// Verifies that a refresh that verified the same content makes a stale dataset fresh again.
	/// </summary>
	[Fact]
	public void GetFreshness_AfterUnchangedVerification_ShouldBeFreshAgain()
	{
		var area = AreaPublishing(SourceKind.Zones);
		var clock = new FakeTimeProvider(Verified);
		clock.Advance(TimeSpan.FromHours(40));

		area.PublishDataset(SourceKind.Zones, DatasetSnapshotId.New(), 100, Hash('a'), PublicationGuard.Default, clock.GetUtcNow());

		area.GetFreshness(SourceKind.Zones, clock.GetUtcNow(), FreshnessPolicy.Default).Should().Be(Freshness.Fresh(TimeSpan.Zero));
	}
	#endregion

	#region Failing And Missing Tests
	/// <summary>
	/// Verifies that a refresh failure is invisible while the dataset is fresh and turns a stale dataset into a failing one.
	/// </summary>
	[Fact]
	public void GetFreshness_FailureAfterVerification_ShouldBeFailingOnceStale()
	{
		var area = AreaPublishing(SourceKind.Works);
		var clock = new FakeTimeProvider(Verified);
		var timeout = FailureCode.Create("ParkingBrussels.Timeout").Value;
		clock.Advance(TimeSpan.FromHours(1));
		area.RecordRefreshFailure(SourceKind.Works, timeout, clock.GetUtcNow());

		area.GetFreshness(SourceKind.Works, clock.GetUtcNow(), FreshnessPolicy.Default).Status.Should().Be(FreshnessStatus.Fresh);
		clock.Advance(TimeSpan.FromHours(3));

		area.GetFreshness(SourceKind.Works, clock.GetUtcNow(), FreshnessPolicy.Default)
			.Should().Be(Freshness.Failing(TimeSpan.FromHours(4), timeout));
	}

	/// <summary>
	/// Verifies that a failure older than the last verification leaves a stale dataset stale, not failing.
	/// </summary>
	[Fact]
	public void GetFreshness_FailureBeforeVerification_ShouldStayStale()
	{
		var area = AreaPublishing(SourceKind.Works);
		var clock = new FakeTimeProvider(Verified);
		area.RecordRefreshFailure(SourceKind.Works, FailureCode.Create("ParkingBrussels.Timeout").Value, Verified.AddMinutes(-5));

		clock.Advance(TimeSpan.FromHours(5));

		area.GetFreshness(SourceKind.Works, clock.GetUtcNow(), FreshnessPolicy.Default).Status.Should().Be(FreshnessStatus.Stale);
	}

	/// <summary>
	/// Verifies that a source never published is missing, even after a recorded failure.
	/// </summary>
	[Fact]
	public void GetFreshness_NeverPublished_ShouldBeMissing()
	{
		var area = CoverageArea.Create(AreaCode.Region, AreaKind.Region).Value;
		area.RecordRefreshFailure(SourceKind.Rules, FailureCode.GuardRejected, Verified);

		var freshness = area.GetFreshness(SourceKind.Rules, new FakeTimeProvider(Verified).GetUtcNow(), FreshnessPolicy.Default);

		freshness.Should().Be(Freshness.Missing);
		freshness.Age.Should().BeNull();
	}
	#endregion

	#region Policy Tests
	/// <summary>
	/// Verifies that a configured policy changes the limit of its source.
	/// </summary>
	[Fact]
	public void GetFreshness_ConfiguredPolicy_ShouldUseItsAge()
	{
		var ages = FreshnessPolicy.Default.MaximumAges.ToDictionary(pair => pair.Key, pair => pair.Value);
		ages[SourceKind.Zones] = TimeSpan.FromHours(1);
		var policy = FreshnessPolicy.Create(ages).Value;
		var area = AreaPublishing(SourceKind.Zones);
		var clock = new FakeTimeProvider(Verified);

		clock.Advance(TimeSpan.FromHours(2));

		area.GetFreshness(SourceKind.Zones, clock.GetUtcNow(), policy).Status.Should().Be(FreshnessStatus.Stale);
	}

	/// <summary>
	/// Verifies that a policy lacking a source, or with an age that is not positive, is refused.
	/// </summary>
	[Fact]
	public void FreshnessPolicy_Create_Incomplete_ShouldFail()
	{
		var lacking = FreshnessPolicy.Default.MaximumAges.Where(pair => pair.Key != SourceKind.Works).ToDictionary(pair => pair.Key, pair => pair.Value);
		var zero = FreshnessPolicy.Default.MaximumAges.ToDictionary(pair => pair.Key, pair => pair.Value);
		zero[SourceKind.Works] = TimeSpan.Zero;

		FreshnessPolicy.Create(null).Error.Should().Be(CoverageAreaErrors.FreshnessPolicyInvalid);
		FreshnessPolicy.Create(lacking).Error.Should().Be(CoverageAreaErrors.FreshnessPolicyInvalid);
		FreshnessPolicy.Create(zero).Error.Should().Be(CoverageAreaErrors.FreshnessPolicyInvalid);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Creates the area that serves a source with a dataset of 100 rows verified at <see cref="Verified"/>.
	/// </summary>
	/// <param name="source">The source.</param>
	/// <returns>The area.</returns>
	private static CoverageArea AreaPublishing(SourceKind source)
	{
		var regional = source is SourceKind.Rules or SourceKind.Works or SourceKind.CarParks or SourceKind.Chargers or SourceKind.AreaOutlines;
		var area = regional
			? CoverageArea.Create(AreaCode.Region, AreaKind.Region).Value
			: CoverageArea.Create(AreaCode.Create(CoverageArea.CityOfBrusselsCode).Value, AreaKind.Municipality).Value;
		area.PublishDataset(source, DatasetSnapshotId.New(), 100, Hash('a'), PublicationGuard.Default, Verified).IsSuccess.Should().BeTrue();
		return area;
	}

	/// <summary>
	/// Creates a content hash of one repeated hexadecimal digit.
	/// </summary>
	/// <param name="digit">The digit.</param>
	/// <returns>The hash.</returns>
	private static ContentHash Hash(char digit) => ContentHash.Create(new string(digit, 64)).Value;
	#endregion
}
