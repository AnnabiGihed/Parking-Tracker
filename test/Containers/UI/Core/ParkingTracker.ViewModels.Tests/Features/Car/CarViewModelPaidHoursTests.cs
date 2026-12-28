using NSubstitute;
using ParkingTracker.Application.Features.ParkingDetection.Abstractions;
using ParkingTracker.Domain.Features.Cars.ValueObjects;
using ParkingTracker.Domain.Features.Cars.ValueObjects.MoveCar;
using ParkingTracker.ViewModels.Tests.Features.Shared.TestDoubles;

namespace ParkingTracker.ViewModels.Tests.Features.Car;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for the alerts before the paid hours on the Car tab: when the planner is called and what the line under
///              the headline says.
/// </summary>
public sealed class CarViewModelPaidHoursTests
{
	#region Static Instances
	/// <summary>
	/// A car saved at the start of the tests.
	/// </summary>
	private static readonly ParkedCar Parked = new(UiFixture.Here, UiFixture.Start, "Paid parking", "Rue Test", 8);

	/// <summary>
	/// A plan whose first start is tomorrow at 09:00 in Brussels.
	/// </summary>
	private static readonly MoveCarPlan Tomorrow = new([new DateTimeOffset(2026, 11, 18, 9, 0, 0, TimeSpan.FromHours(1))], MoveCarKind.Pay);
	#endregion

	#region Planning Tests
	/// <summary>
	/// Verifies that opening the app refreshes the alerts without waiting for the answer.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task LoadAsync_ShouldRefreshWithoutWaiting()
	{
		using var ui = Saved();
		var answer = new TaskCompletionSource();
		ui.Planner.RefreshAsync(Arg.Any<CancellationToken>()).Returns(answer.Task);

		await ui.Car.LoadAsync();

		await ui.Planner.Received(1).RefreshAsync(Arg.Any<CancellationToken>());
		answer.Task.IsCompleted.Should().BeFalse();
	}

	/// <summary>
	/// Verifies that the return of the network refreshes the alerts.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task HandleNetworkReturnedAsync_ShouldRefresh()
	{
		using var ui = Saved();

		await ui.Car.HandleNetworkReturnedAsync();

		await ui.Planner.Received(1).RefreshAsync(Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a car saved by hand is planned again and that the permission is asked only when there is an alert.
	/// </summary>
	/// <param name="hasPlan">Whether the planning found an alert.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task SaveHereAsync_ShouldReplanAndAskOnlyForAPlannedAlert(bool hasPlan)
	{
		using var ui = new UiFixture();
		ui.Planner.CurrentPlan.Returns(hasPlan ? Tomorrow : null);
		await ui.Spot.HandleMapClickAsync(UiFixture.Here);

		await ui.Car.SaveHereAsync();

		await ui.Planner.Received(1).ReplanAsync(Arg.Is<ParkedCar>(car => car.Point == UiFixture.Here), Arg.Any<CancellationToken>());
		await ui.Notifier.Received(hasPlan ? 1 : 0).RequestPermissionAsync(Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a chosen space and "on the street" plan again, and "in a car park" removes the alerts.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ChangingThePlace_ShouldReplanOrCancel()
	{
		using var ui = Saved();
		await ui.Car.LoadAsync();

		await ui.Car.MoveToSpaceAsync(Parked, UiFixture.Here);
		await ui.Planner.Received(1).ReplanAsync(Arg.Is<ParkedCar>(car => car.SpaceConfirmed), Arg.Any<CancellationToken>());

		await ui.Car.SayInCarParkAsync();
		await ui.Planner.Received(1).CancelAsync(Arg.Any<CancellationToken>());

		await ui.Car.SayOnStreetAsync();
		await ui.Planner.Received(2).ReplanAsync(Arg.Any<ParkedCar>(), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that "I left" removes the alerts after the car is cleared, leaves their alarms to the planner, and that "Undo" plans
	/// them again.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ForgetAsync_ThenUndo_ShouldCancelAfterTheClearAndReplan()
	{
		using var ui = Saved();
		await ui.Car.LoadAsync();

		await ui.Car.ForgetAsync();

		Received.InOrder(() =>
		{
			_ = ui.Settings.LeaveCarAsync(Arg.Any<ParkedCar>());
			_ = ui.Planner.CancelAsync(Arg.Any<CancellationToken>());
		});
		await ui.Alarms.DidNotReceive().CancelAsync(ReminderGroup.PaidHours, Arg.Any<CancellationToken>());
		ui.Settings.GetCarAsync().Returns((ParkedCar?)null);
		await ui.Toast.RunActionAsync();

		await ui.Planner.Received(1).ReplanAsync(Parked, Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a saved card refreshes the alerts and the home screen widget.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task AnnounceSavedCardAsync_ShouldRefresh()
	{
		using var ui = new UiFixture();

		await ui.Card.AnnounceSavedCardAsync(first: false);

		await ui.Planner.Received(1).RefreshAsync(Arg.Any<CancellationToken>());
		await ui.Widget.Received(1).RefreshAsync(Arg.Any<CancellationToken>());
	}
	#endregion

	#region Line Tests
	/// <summary>
	/// Verifies that the line names the start and, only when these alerts can be shown, the alert.
	/// </summary>
	/// <param name="allowed">Whether the alerts before the paid hours are allowed.</param>
	/// <param name="expected">The line.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(true, "Paid hours start tomorrow at 09:00. We'll warn you at 08:30.")]
	[InlineData(false, "Paid hours start tomorrow at 09:00.")]
	public async Task PaidHoursText_PlannedCar_ShouldSayWhenItWarns(bool allowed, string expected)
	{
		using var ui = Saved();
		ui.Notifier.ArePaidHoursAlertsAllowedAsync(Arg.Any<CancellationToken>()).Returns(allowed);
		ui.Planner.CurrentPlan.Returns(Tomorrow);

		await ui.Car.LoadAsync();

		ui.Car.PaidHoursText.Should().Be(expected);
	}

	/// <summary>
	/// Verifies that an alert that is past is not promised.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task PaidHoursText_AlertPast_ShouldNotPromiseIt()
	{
		using var ui = Saved();
		ui.Planner.CurrentPlan.Returns(new MoveCarPlan([UiFixture.Start.AddMinutes(20)], MoveCarKind.Pay));

		await ui.Car.LoadAsync();

		ui.Car.PaidHoursText.Should().Be("Paid hours start today at 11:20.");
	}

	/// <summary>
	/// Verifies that there is no line without a car or without a plan, and that a change of the plan updates the screen.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task PaidHoursText_NoCarOrPlan_ShouldBeEmptyAndFollowThePlan()
	{
		using var ui = Saved();
		using var empty = new UiFixture();
		empty.Planner.CurrentPlan.Returns(Tomorrow);
		await ui.Car.LoadAsync();
		var changes = 0;
		ui.Car.Changed += (_, _) => changes++;

		ui.Planner.Changed += Raise.Event();

		empty.Car.PaidHoursText.Should().BeEmpty();
		ui.Car.PaidHoursText.Should().BeEmpty();
		changes.Should().Be(1);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Builds a fixture with <see cref="Parked"/> saved.
	/// </summary>
	/// <returns>The fixture.</returns>
	private static UiFixture Saved() => new(settings => settings.GetCarAsync().Returns(Parked));
	#endregion
}
