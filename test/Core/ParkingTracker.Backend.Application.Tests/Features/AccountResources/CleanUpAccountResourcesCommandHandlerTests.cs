using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using ParkingTracker.Backend.Application.Features.AccountResources.Abstractions;
using ParkingTracker.Backend.Application.Features.AccountResources.Commands.CleanUpAccountResources;

namespace ParkingTracker.Backend.Application.Tests.Features.AccountResources;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests of <see cref="CleanUpAccountResourcesCommandHandler"/> (ADR-0043): the cut-off is 30 days before today for the
///              forgotten sessions, and the answer carries only the count.
/// </summary>
public sealed class CleanUpAccountResourcesCommandHandlerTests
{
	#region Tests
	/// <summary>
	/// Verifies that the sessions are cleared with the cut-off 30 days before today and that the count is the answer.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_ShouldClearSessionsWithTheCutOffThirtyDaysBack()
	{
		var maintenance = Substitute.For<IAccountMaintenanceStore>();
		_ = maintenance.ClearStaleParkingSessionsAsync(Arg.Any<DateOnly>(), Arg.Any<DateOnly>(), Arg.Any<CancellationToken>()).Returns(2);
		var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 31, 2, 0, 0, TimeSpan.Zero));
		_ = maintenance.DeleteExpiredCarShareCodesAsync(Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>()).Returns(3);
		var handler = new CleanUpAccountResourcesCommandHandler(maintenance, clock);

		var result = await handler.Handle(new CleanUpAccountResourcesCommand(), CancellationToken.None);

		result.IsSuccess.Should().BeTrue();
		result.Value.Should().Be(new CleanUpAccountResourcesResponse(2, 3));
		await maintenance.Received(1).DeleteExpiredCarShareCodesAsync(clock.GetUtcNow(), Arg.Any<CancellationToken>());
		var cutoff = new DateOnly(2026, 12, 1);
		await maintenance.Received(1).ClearStaleParkingSessionsAsync(cutoff, new DateOnly(2026, 12, 31), Arg.Any<CancellationToken>());
	}
	#endregion
}
