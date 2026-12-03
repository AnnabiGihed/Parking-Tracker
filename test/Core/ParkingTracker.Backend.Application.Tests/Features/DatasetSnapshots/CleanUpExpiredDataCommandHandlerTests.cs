using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Abstractions;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Commands.CleanUpExpiredData;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Models;

namespace ParkingTracker.Backend.Application.Tests.Features.DatasetSnapshots;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="CleanUpExpiredDataCommandHandler"/> with the cleaner replaced: the cutoffs are the retention
///              periods counted back from the clock, and the counts of the cleaner are returned.
/// </summary>
public sealed class CleanUpExpiredDataCommandHandlerTests
{
	#region Handle Tests
	/// <summary>
	/// Verifies that the cutoffs follow the retention periods and the counts come back unchanged.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_ShouldPassTheRetentionCutoffsAndReturnTheCounts()
	{
		var now = new DateTimeOffset(2026, 12, 2, 4, 10, 0, TimeSpan.Zero);
		var cleaner = Substitute.For<IExpiredDataCleaner>();
		CleanupCutoffs? seen = null;
		var counts = new CleanupCounts(1, 2, 3, 4);
		_ = cleaner.DeleteExpiredAsync(Arg.Do<CleanupCutoffs>(cutoffs => seen = cutoffs), Arg.Any<CancellationToken>()).Returns(Task.FromResult(counts));

		var result = await new CleanUpExpiredDataCommandHandler(cleaner, new FakeTimeProvider(now)).Handle(new CleanUpExpiredDataCommand(), CancellationToken.None);

		result.Value.Should().Be(counts);
		seen.Should().NotBeNull();
		seen.SupersededReplacedBeforeUtc.Should().Be(now.UtcDateTime.AddDays(-7));
		seen.RejectedBeforeUtc.Should().Be(now.UtcDateTime.AddDays(-30));
		seen.StagedBeforeUtc.Should().Be(now.UtcDateTime.AddDays(-1));
		seen.RunsStartedBeforeUtc.Should().Be(now.UtcDateTime.AddDays(-400));
	}
	#endregion
}
