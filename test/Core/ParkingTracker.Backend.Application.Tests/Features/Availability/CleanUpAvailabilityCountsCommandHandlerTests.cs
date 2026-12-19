using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using ParkingTracker.Backend.Application.Features.Availability.Abstractions;
using ParkingTracker.Backend.Application.Features.Availability.Commands.CleanUpCounts;
using ParkingTracker.Backend.Application.Features.Availability.Models;

namespace ParkingTracker.Backend.Application.Tests.Features.Availability;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="CleanUpAvailabilityCountsCommandHandler"/> (ADR-0045 section 5): counters are cut off 24 hours back
///              and daily totals 30 Brussels days back.
/// </summary>
public sealed class CleanUpAvailabilityCountsCommandHandlerTests
{
	#region Tests
	/// <summary>
	/// Verifies the two cut-offs and that the counts of the store come back.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_ShouldCutTheCountersAt24HoursAndTheTotalsAt30Days()
	{
		var counts = Substitute.For<IAvailabilityCountStore>();
		_ = counts.DeleteExpiredAsync(Arg.Any<DateTimeOffset>(), Arg.Any<DateOnly>(), Arg.Any<CancellationToken>()).Returns(new DeletedCounts(4, 1));
		var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 18, 23, 30, 0, TimeSpan.Zero));

		var result = await new CleanUpAvailabilityCountsCommandHandler(counts, clock).Handle(new CleanUpAvailabilityCountsCommand(), CancellationToken.None);

		result.Value.Should().Be(new DeletedCounts(4, 1));
		await counts.Received(1).DeleteExpiredAsync(new DateTimeOffset(2026, 12, 17, 23, 30, 0, TimeSpan.Zero), new DateOnly(2026, 11, 19), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that the handler refuses a missing store or clock.
	/// </summary>
	[Fact]
	public void Constructor_MissingArgument_ShouldBeRefused()
	{
		((Func<object>)(() => new CleanUpAvailabilityCountsCommandHandler(null!, TimeProvider.System))).Should().Throw<ArgumentNullException>();
		((Func<object>)(() => new CleanUpAvailabilityCountsCommandHandler(Substitute.For<IAvailabilityCountStore>(), null!))).Should().Throw<ArgumentNullException>();
	}
	#endregion
}
