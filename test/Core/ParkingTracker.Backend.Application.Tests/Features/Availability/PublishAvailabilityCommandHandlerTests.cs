using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using ParkingTracker.Backend.Application.Features.Availability.Abstractions;
using ParkingTracker.Backend.Application.Features.Availability.Commands.Publish;
using ParkingTracker.Backend.Application.Features.Availability.Models;
using ParkingTracker.Backend.Application.Features.Availability.Services;
using ParkingTracker.Domain.Features.Availability.ValueObjects;

namespace ParkingTracker.Backend.Application.Tests.Features.Availability;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="PublishAvailabilityCommandHandler"/> (ADR-0045 section 3) with the ports replaced: the window read
///              (the three closed buckets before the boundary), the activation of the region at 50 opted-in accounts, the areas and the
///              keys that are published, a feature that is off, a failed read that leaves the old state to expire, and the daily total of the published segments.
/// </summary>
public sealed class PublishAvailabilityCommandHandlerTests
{
	#region Fields
	/// <summary>
	/// The clock; 14:37 UTC on 2026-12-18, so the boundary is 14:30.
	/// </summary>
	private readonly FakeTimeProvider clock = new(new DateTimeOffset(2026, 12, 18, 14, 37, 0, TimeSpan.Zero));

	/// <summary>
	/// The settings.
	/// </summary>
	private readonly IAvailabilitySettings settings = Substitute.For<IAvailabilitySettings>();

	/// <summary>
	/// Counts the opted-in accounts.
	/// </summary>
	private readonly IAvailabilityAccountReader accounts = Substitute.For<IAvailabilityAccountReader>();

	/// <summary>
	/// Reads the segments.
	/// </summary>
	private readonly IAvailabilitySegmentStore segments = Substitute.For<IAvailabilitySegmentStore>();

	/// <summary>
	/// Reads the counters.
	/// </summary>
	private readonly IAvailabilityCountStore counts = Substitute.For<IAvailabilityCountStore>();

	/// <summary>
	/// The real holder of the state.
	/// </summary>
	private readonly PublishedAvailabilityState published = new();
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="PublishAvailabilityCommandHandlerTests"/> class with the feature on, 50 accounts, and
	/// two enabled segments in two areas, one of which has three departures in the last bucket.
	/// </summary>
	public PublishAvailabilityCommandHandlerTests()
	{
		_ = settings.Enabled.Returns(true);
		_ = accounts.CountOptedInSeenSinceAsync(Arg.Any<DateOnly>(), Arg.Any<CancellationToken>()).Returns(50);
		_ = segments.ReadPublishableAsync(Arg.Any<CancellationToken>()).Returns([new PublishableSegment("busy", "ixelles"), new PublishableSegment("quiet", "uccle")]);
		_ = counts.ReadBucketsAsync(Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
			.Returns([new BucketCount("busy", new DateTimeOffset(2026, 12, 18, 14, 20, 0, TimeSpan.Zero), 0, 3), new BucketCount("quiet", new DateTimeOffset(2026, 12, 18, 14, 20, 0, TimeSpan.Zero), 0, 2)]);
	}
	#endregion

	#region Publication Tests
	/// <summary>
	/// Verifies that the handler reads the three closed buckets before the boundary and publishes the available segment under its area, the
	/// other area being enabled with nothing available, valid until the next boundary.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_ActivatedRegion_ShouldPublishTheAvailableSegmentsByArea()
	{
		var result = await Handle();

		result.Value.Should().Be(1);
		await counts.Received(1).ReadBucketsAsync(new DateTimeOffset(2026, 12, 18, 14, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 12, 18, 14, 30, 0, TimeSpan.Zero), Arg.Any<CancellationToken>());
		var state = published.Read(clock.GetUtcNow());
		state.Should().NotBeNull();
		state.AsOf.Should().Be(new DateTimeOffset(2026, 12, 18, 14, 30, 0, TimeSpan.Zero));
		state.ValidUntil.Should().Be(new DateTimeOffset(2026, 12, 18, 14, 40, 0, TimeSpan.Zero));
		state.AvailableByArea["ixelles"].Should().Equal("busy");
		state.AvailableByArea["uccle"].Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that the activity window of 30 days is counted from today.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_ShouldCountTheOptedInAccountsSeenInTheLastThirtyDays()
	{
		_ = await Handle();

		await accounts.Received(1).CountOptedInSeenSinceAsync(new DateOnly(2026, 11, 18), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that with 49 opted-in accounts nothing is published and no area is enabled, and that 50 enable them.
	/// </summary>
	/// <param name="optedIn">The opted-in accounts seen.</param>
	/// <param name="areas">The number of enabled areas.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(49, 0)]
	[InlineData(50, 2)]
	public async Task Handle_OptedInAccounts_ShouldActivateTheRegionAtFifty(int optedIn, int areas)
	{
		_ = accounts.CountOptedInSeenSinceAsync(Arg.Any<DateOnly>(), Arg.Any<CancellationToken>()).Returns(optedIn);

		var result = await Handle();

		result.Value.Should().Be(areas == 0 ? 0 : 1);
		published.Read(clock.GetUtcNow())!.AvailableByArea.Should().HaveCount(areas);
	}

	/// <summary>
	/// Verifies that the published segments are added to the daily totals, and that a boundary with none adds nothing.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_ShouldAddThePublishedSegmentsToTheDailyTotalsOnlyWhenThereAreSome()
	{
		_ = await Handle();
		await counts.Received(1).AddDailyTotalsAsync(new DateOnly(2026, 12, 18), 0, 0, 1, Arg.Any<CancellationToken>());

		counts.ClearReceivedCalls();
		_ = counts.ReadBucketsAsync(Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>()).Returns([]);
		_ = await Handle();

		await counts.DidNotReceiveWithAnyArgs().AddDailyTotalsAsync(default, default, default, default, default);
	}

	/// <summary>
	/// Verifies that a second publication of the same boundary, as when the start-up run is followed by an early timer, adds nothing to the
	/// daily totals, and that the next boundary adds again.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_SecondRunOfTheSameBoundary_ShouldAddTheSegmentsToTheDailyTotalsOnce()
	{
		_ = await Handle();
		clock.Advance(TimeSpan.FromMinutes(1));
		var repeat = await Handle();

		repeat.Value.Should().Be(1);
		await counts.Received(1).AddDailyTotalsAsync(Arg.Any<DateOnly>(), 0, 0, 1, Arg.Any<CancellationToken>());

		clock.Advance(TimeSpan.FromMinutes(10));
		_ = await Handle();

		await counts.Received(2).AddDailyTotalsAsync(Arg.Any<DateOnly>(), 0, 0, 1, Arg.Any<CancellationToken>());
	}
	#endregion

	#region Off And Failure Tests
	/// <summary>
	/// Verifies that with the feature off nothing is read and a state published earlier is removed.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_FeatureOff_ShouldPublishNothingAndClearTheState()
	{
		_ = await Handle();
		_ = settings.Enabled.Returns(false);

		var result = await Handle();

		result.Value.Should().Be(0);
		published.Read(clock.GetUtcNow()).Should().BeNull();
		await accounts.Received(1).CountOptedInSeenSinceAsync(Arg.Any<DateOnly>(), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a failed computation leaves the earlier state in place, and that the state stops being served when the next boundary
	/// has passed without a success.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_Failure_ShouldLeaveTheStateToExpireAtItsOwnBoundary()
	{
		_ = await Handle();
		_ = counts.ReadBucketsAsync(Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>()).Returns<IReadOnlyList<BucketCount>>(_ => throw new InvalidOperationException("database down"));
		clock.Advance(TimeSpan.FromMinutes(2));

		var failing = async () => await Handle().ConfigureAwait(false);

		await failing.Should().ThrowAsync<InvalidOperationException>();
		published.Read(clock.GetUtcNow()).Should().NotBeNull("the boundary has not passed yet");
		clock.Advance(TimeSpan.FromMinutes(2));
		published.Read(clock.GetUtcNow()).Should().BeNull("the next boundary passed without a success");
	}

	/// <summary>
	/// Verifies that the handler refuses a missing port or clock.
	/// </summary>
	[Fact]
	public void Constructor_MissingArgument_ShouldBeRefused()
	{
		((Func<object>)(() => new PublishAvailabilityCommandHandler(null!, accounts, segments, counts, published, clock))).Should().Throw<ArgumentNullException>();
		((Func<object>)(() => new PublishAvailabilityCommandHandler(settings, null!, segments, counts, published, clock))).Should().Throw<ArgumentNullException>();
		((Func<object>)(() => new PublishAvailabilityCommandHandler(settings, accounts, null!, counts, published, clock))).Should().Throw<ArgumentNullException>();
		((Func<object>)(() => new PublishAvailabilityCommandHandler(settings, accounts, segments, null!, published, clock))).Should().Throw<ArgumentNullException>();
		((Func<object>)(() => new PublishAvailabilityCommandHandler(settings, accounts, segments, counts, null!, clock))).Should().Throw<ArgumentNullException>();
		((Func<object>)(() => new PublishAvailabilityCommandHandler(settings, accounts, segments, counts, published, null!))).Should().Throw<ArgumentNullException>();
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Runs the handler.
	/// </summary>
	/// <returns>A task with the result.</returns>
	private Task<Pivot.Framework.Domain.Shared.Result<int>> Handle()
	{
		return new PublishAvailabilityCommandHandler(settings, accounts, segments, counts, published, clock).Handle(new PublishAvailabilityCommand(), CancellationToken.None);
	}
	#endregion
}
