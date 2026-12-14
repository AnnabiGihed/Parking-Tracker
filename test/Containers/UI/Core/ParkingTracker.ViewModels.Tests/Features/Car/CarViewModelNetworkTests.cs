using NSubstitute;
using ParkingTracker.Application.Features.SpotDecisions.Queries.DecideSpot;
using ParkingTracker.Domain.Features.Cars.ValueObjects;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Decisions;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Reasons;
using ParkingTracker.ViewModels.Resources;
using ParkingTracker.ViewModels.Tests.Features.Shared.TestDoubles;

namespace ParkingTracker.ViewModels.Tests.Features.Car;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Tests what the Car tab does with a parked car that comes from the server (ADR-0043): the headline is rebuilt by checking the
///              place again, the pending write is flushed and the place is checked again when the network returns, and a changed answer updates
///              the notification.
/// </summary>
public sealed class CarViewModelNetworkTests
{
	#region Restore Tests
	/// <summary>
	/// Verifies that a car restored from the server (no headline) gets its headline from a new check of the place, kept in memory only.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task LoadAsync_CarWithoutHeadline_ShouldRebuildItByCheckingThePlace()
	{
		using var ui = new UiFixture(settings => settings.GetCarAsync().Returns(new ParkedCar(UiFixture.Here, UiFixture.Start, string.Empty, "Rue")));

		await ui.Car.LoadAsync();

		ui.Car.Car!.Status.Should().NotBeEmpty().And.Be(ui.Spot.LastHeadline);
		ui.Car.AppSaid.Should().Be(ui.Spot.LastHeadline);
		await ui.Settings.DidNotReceiveWithAnyArgs().SaveCarAsync(null!);
		await ui.Notifier.DidNotReceiveWithAnyArgs().NotifyAsync(null!, null!);
	}

	/// <summary>
	/// Verifies that a car that already has a headline is not checked again by a plain load.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task LoadAsync_CarWithHeadline_ShouldNotCheckAgain()
	{
		using var ui = new UiFixture(settings => settings.GetCarAsync().Returns(new ParkedCar(UiFixture.Here, UiFixture.Start, "Allowed", "Rue")));
		ui.Sender.ClearReceivedCalls();

		await ui.Car.LoadAsync();

		ui.Car.Car!.Status.Should().Be("Allowed");
		await ui.Sender.DidNotReceiveWithAnyArgs().Send(Arg.Any<DecideSpotQuery>());
	}
	#endregion

	#region Network Return Tests
	/// <summary>
	/// Verifies that the return of the network writes the pending change first, then checks the place again, and announces a changed answer.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task HandleNetworkReturnedAsync_ChangedAnswer_ShouldFlushRecheckAndNotify()
	{
		using var ui = new UiFixture(settings => settings.GetCarAsync().Returns(new ParkedCar(UiFixture.Here, UiFixture.Start, "Can't verify", "Rue")));
		await ui.Car.LoadAsync();
		ui.AnswerChecks(SpotDecision.CantVerify(DecisionReason.Of(ReasonCode.Offline)));

		await ui.Car.HandleNetworkReturnedAsync();

		await ui.Flusher.Received(1).FlushAsync(Arg.Any<CancellationToken>());
		ui.Car.Car!.Status.Should().Be(ui.Spot.LastHeadline).And.NotBe("Can't verify");
		await ui.Notifier.Received(1).NotifyAsync(CarTabTexts.StatusUpdatedTitle, ui.Spot.LastHeadline, Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that an answer that did not change sends no notification.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task HandleNetworkReturnedAsync_SameAnswer_ShouldNotNotify()
	{
		using var ui = new UiFixture(settings => settings.GetCarAsync().Returns(new ParkedCar(UiFixture.Here, UiFixture.Start, string.Empty, "Rue")));
		await ui.Car.LoadAsync();

		await ui.Car.HandleNetworkReturnedAsync();

		await ui.Flusher.Received(1).FlushAsync(Arg.Any<CancellationToken>());
		await ui.Notifier.DidNotReceiveWithAnyArgs().NotifyAsync(null!, null!);
	}

	/// <summary>
	/// Verifies that without a parked car the return of the network only writes the pending change.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task HandleNetworkReturnedAsync_NoCar_ShouldOnlyFlush()
	{
		using var ui = new UiFixture();

		await ui.Car.HandleNetworkReturnedAsync();

		await ui.Flusher.Received(1).FlushAsync(Arg.Any<CancellationToken>());
		await ui.Notifier.DidNotReceiveWithAnyArgs().NotifyAsync(null!, null!);
	}
	#endregion
}
