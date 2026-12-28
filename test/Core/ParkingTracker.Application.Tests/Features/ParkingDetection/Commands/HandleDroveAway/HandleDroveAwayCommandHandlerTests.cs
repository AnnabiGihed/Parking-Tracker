using NSubstitute;
using ParkingTracker.Application.Features.Availability.Abstractions;
using ParkingTracker.Application.Features.CarSharing.Abstractions;
using ParkingTracker.Application.Features.CarSharing.Services;
using ParkingTracker.Application.Features.ClientConfig.Abstractions;
using ParkingTracker.Application.Features.ParkingDetection.Abstractions;
using ParkingTracker.Application.Features.ParkingDetection.Commands.HandleDroveAway;
using ParkingTracker.Application.Features.ParkingDetection.Services;
using ParkingTracker.Application.Features.ParkingDetection.Services.MoveCar;
using ParkingTracker.Application.Features.Shared.Abstractions;
using ParkingTracker.Application.Resources;
using ParkingTracker.Domain.Features.Cars.ValueObjects;
using ParkingTracker.Domain.Features.Cars.ValueObjects.Timers;
using ParkingTracker.Domain.Features.ParkingDetection.ValueObjects;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using Pivot.Framework.Application.Abstractions.Messaging;

namespace ParkingTracker.Application.Tests.Features.ParkingDetection.Commands.HandleDroveAway;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="HandleDroveAwayCommandHandler"/>: when the user drove away the car, the timer and its alarms
///              are cleared and one notification is sent, or none while the app is on screen; with no car, or when the user has not
///              left it, nothing changes.
/// </summary>
public sealed class HandleDroveAwayCommandHandlerTests
{
	#region Static Instances
	/// <summary>
	/// When the car was saved.
	/// </summary>
	private static readonly DateTimeOffset Saved = new(2026, 12, 10, 9, 0, 0, TimeSpan.Zero);

	/// <summary>
	/// Where the car stands.
	/// </summary>
	private static readonly GeoPoint Spot = new(50.8265, 4.3650);

	/// <summary>
	/// A fix at vehicle speed after the user entered the vehicle.
	/// </summary>
	private static readonly GpsFix Driving = new(Spot, 8, 9, Saved.AddMinutes(6));
	#endregion

	#region Test Infrastructure
	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : The handler over substitutes, and the substitutes the assertions read.
	/// </summary>
	/// <param name="Handler">The handler.</param>
	/// <param name="Settings">The settings substitute.</param>
	/// <param name="Alarms">The alarm scheduler substitute.</param>
	/// <param name="Notifier">The notifier substitute.</param>
	/// <param name="Availability">The substitute for the sender of spot availability events.</param>
	/// <param name="Planner">The substitute for the planner of the alerts before the paid hours.</param>
	private sealed record Setup(HandleDroveAwayCommandHandler Handler, ISettingsStore Settings, IAlarmScheduler Alarms, INotifier Notifier, IAvailabilitySender Availability, IMoveCarAlertPlanner Planner);

	/// <summary>
	/// Builds the handler with a saved car, or none.
	/// </summary>
	/// <param name="hasCar">Whether a car is saved.</param>
	/// <param name="visible">Whether the app is on screen.</param>
	/// <returns>The handler and its substitutes.</returns>
	private static Setup Build(bool hasCar, bool visible = false)
	{
		var settings = Substitute.For<ISettingsStore>();
		settings.GetCarAsync().Returns(hasCar ? new ParkedCar(Spot, Saved, "Paid parking", string.Empty, 8) : null);
		var alarms = Substitute.For<IAlarmScheduler>();
		var notifier = Substitute.For<INotifier>();
		var visibility = Substitute.For<IAppVisibility>();
		visibility.IsVisible.Returns(visible);
		var availability = Substitute.For<IAvailabilitySender>();
		var planner = Substitute.For<IMoveCarAlertPlanner>();
		return new Setup(new HandleDroveAwayCommandHandler(settings, alarms, notifier, visibility, availability, planner, new TimerRestorer(settings, alarms, TimeProvider.System), new CarDecider(Substitute.For<ISender>(), Substitute.For<ICarShareStore>(), Substitute.For<ICarShareClient>(), Substitute.For<IClientConfigProvider>(), settings, TimeProvider.System)), settings, alarms, notifier, availability, planner);
	}

	/// <summary>
	/// Builds the command of a user who entered a vehicle after the car was saved and then drove.
	/// </summary>
	/// <returns>The command.</returns>
	private static HandleDroveAwayCommand Drove() => new(Saved.AddMinutes(5), null, Driving, Driving);
	#endregion

	#region Handle Tests
	/// <summary>
	/// Verifies that driving away clears the car, the timer and the alarms, and notifies once.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_DroveAway_ShouldClearCarTimerAndAlarmsAndNotifyOnce()
	{
		var setup = Build(hasCar: true);

		var result = await setup.Handler.Handle(Drove(), CancellationToken.None);

		result.Value.Should().Be(DroveAwayOutcome.Notified);
		await setup.Settings.Received(1).LeaveCarAsync(Arg.Any<ParkedCar>());
		await setup.Alarms.Received(1).CancelAsync(ReminderGroup.Timer, Arg.Any<CancellationToken>());
		await setup.Notifier.Received(1).NotifyDepartureAsync(CarTexts.DroveAwayTitle, CarTexts.DroveAwayBody, Arg.Any<CancellationToken>());
		await setup.Notifier.DidNotReceiveWithAnyArgs().NotifyAsync(default!, default!, default);
	}

	/// <summary>
	/// Verifies that the alerts before the paid hours are removed only after the car is cleared, so that a refresh in between finds
	/// no car.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_DroveAway_ShouldCancelThePaidHoursAlertsAfterClearingTheCar()
	{
		var setup = Build(hasCar: true);

		await setup.Handler.Handle(Drove(), CancellationToken.None);

		Received.InOrder(() =>
		{
			_ = setup.Settings.LeaveCarAsync(Arg.Any<ParkedCar>());
			_ = setup.Planner.CancelAsync(Arg.Any<CancellationToken>());
		});
		await setup.Alarms.DidNotReceive().CancelAsync(ReminderGroup.PaidHours, Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that the departure is offered with the place and the accuracy of the parked car, and only once the car is cleared.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_DroveAway_ShouldOfferTheParkedPlaceAfterClearingTheCar()
	{
		var setup = Build(hasCar: true);

		await setup.Handler.Handle(Drove(), CancellationToken.None);

		Received.InOrder(() =>
		{
			_ = setup.Settings.LeaveCarAsync(Arg.Any<ParkedCar>());
			_ = setup.Availability.ReportLeftAsync(Spot, 8);
		});
	}

	/// <summary>
	/// Verifies that a clear that fails offers nothing, so that the next fix cannot repeat the event.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_ClearFails_ShouldOfferNothing()
	{
		var setup = Build(hasCar: true);
		setup.Settings.LeaveCarAsync(Arg.Any<ParkedCar>()).Returns(_ => Task.FromException<CarLeaveOutcome>(new InvalidOperationException("Storage down")));

		var act = () => setup.Handler.Handle(Drove(), CancellationToken.None);

		await act.Should().ThrowAsync<InvalidOperationException>();
		_ = setup.Availability.DidNotReceiveWithAnyArgs().ReportLeftAsync(default, default);
	}

	/// <summary>
	/// Verifies that a saved car that the user has not left offers nothing, keeps the car and answers "still parked".
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_CarNotLeft_ShouldOfferNothingAndStayParked()
	{
		var setup = Build(hasCar: true);

		var result = await setup.Handler.Handle(new HandleDroveAwayCommand(Saved.AddMinutes(-10), null, null, null), CancellationToken.None);

		result.Value.Should().Be(DroveAwayOutcome.StillParked);
		await setup.Settings.DidNotReceive().LeaveCarAsync(Arg.Any<ParkedCar>());
		_ = setup.Availability.DidNotReceiveWithAnyArgs().ReportLeftAsync(default, default);
	}

	/// <summary>
	/// Verifies that with the app on screen the parked state ends without a notification.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_DroveAwayWithAppOnScreen_ShouldClearAndNotNotify()
	{
		var setup = Build(hasCar: true, visible: true);

		var result = await setup.Handler.Handle(Drove(), CancellationToken.None);

		result.Value.Should().Be(DroveAwayOutcome.OnScreen);
		await setup.Settings.Received(1).LeaveCarAsync(Arg.Any<ParkedCar>());
		await setup.Notifier.DidNotReceiveWithAnyArgs().NotifyAsync(default!, default!, default);
		await setup.Notifier.DidNotReceiveWithAnyArgs().NotifyDepartureAsync(default!, default!, default);
	}

	/// <summary>
	/// Verifies that when the alarms cannot be cancelled the car stays saved, so that the next fix asks again and the user is still
	/// told.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_AlarmCancelThrows_ShouldKeepTheCar()
	{
		var setup = Build(hasCar: true);
		setup.Alarms.CancelAsync(ReminderGroup.Timer, Arg.Any<CancellationToken>()).Returns(_ => Task.FromException(new InvalidOperationException("Alarm service down")));

		var act = () => setup.Handler.Handle(Drove(), CancellationToken.None);

		await act.Should().ThrowAsync<InvalidOperationException>();
		await setup.Settings.DidNotReceive().LeaveCarAsync(Arg.Any<ParkedCar>());
	}

	/// <summary>
	/// Verifies that with no saved car nothing is cleared or sent.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_NoCar_ShouldDoNothing()
	{
		var setup = Build(hasCar: false);

		var result = await setup.Handler.Handle(Drove(), CancellationToken.None);

		result.Value.Should().Be(DroveAwayOutcome.StillParked);
		await setup.Settings.DidNotReceive().LeaveCarAsync(Arg.Any<ParkedCar>());
		await setup.Notifier.DidNotReceiveWithAnyArgs().NotifyAsync(default!, default!, default);
		await setup.Notifier.DidNotReceiveWithAnyArgs().NotifyDepartureAsync(default!, default!, default);
	}

	/// <summary>
	/// Verifies that a user who did not leave the car keeps it, its timer and its alarms.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_NotLeft_ShouldDoNothing()
	{
		var setup = Build(hasCar: true);
		var near = new GpsFix(Spot, 8, 1, Saved.AddMinutes(6));

		var result = await setup.Handler.Handle(new HandleDroveAwayCommand(Saved.AddMinutes(5), null, near, null), CancellationToken.None);

		result.Value.Should().Be(DroveAwayOutcome.StillParked);
		await setup.Settings.DidNotReceive().LeaveCarAsync(Arg.Any<ParkedCar>());
		await setup.Settings.DidNotReceive().ClearTimerAsync();
		await setup.Alarms.DidNotReceiveWithAnyArgs().CancelAsync(default, default);
		await setup.Notifier.DidNotReceiveWithAnyArgs().NotifyAsync(default!, default!, default);
		await setup.Notifier.DidNotReceiveWithAnyArgs().NotifyDepartureAsync(default!, default!, default);
	}
	#endregion

	#region Other Phone Tests
	/// <summary>
	/// Verifies that when the car was already removed, or a car parked later is saved, nothing is told or reported and the alerts
	/// before the paid hours follow what is saved.
	/// </summary>
	/// <param name="outcome">What became of the car.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(CarLeaveOutcome.AlreadyGone)]
	[InlineData(CarLeaveOutcome.NewerCar)]
	public async Task Handle_CarNotRemovedByUs_ShouldSayNothing(CarLeaveOutcome outcome)
	{
		var setup = Build(hasCar: true);
		setup.Settings.LeaveCarAsync(Arg.Any<ParkedCar>()).Returns(outcome);

		var result = await setup.Handler.Handle(Drove(), CancellationToken.None);

		result.Value.Should().Be(DroveAwayOutcome.StillParked);
		await setup.Notifier.DidNotReceiveWithAnyArgs().NotifyDepartureAsync(default!, default!, default);
		_ = setup.Availability.DidNotReceiveWithAnyArgs().ReportLeftAsync(default, default);
		await setup.Planner.Received(1).RefreshAsync(Arg.Any<CancellationToken>());
		await setup.Planner.DidNotReceiveWithAnyArgs().CancelAsync(default);
	}

	/// <summary>
	/// Verifies that the timer of a car parked later gets its alarms again after those of the old parking were cancelled.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_NewerCar_ShouldPlanItsTimerAgain()
	{
		var setup = Build(hasCar: true);
		setup.Settings.LeaveCarAsync(Arg.Any<ParkedCar>()).Returns(CarLeaveOutcome.NewerCar);
		setup.Settings.GetTimerAsync().Returns(new ParkingTimer(DateTimeOffset.UtcNow.AddHours(1), 60));

		await setup.Handler.Handle(Drove(), CancellationToken.None);

		await setup.Alarms.Received(1).ScheduleAsync(Arg.Is<IReadOnlyList<ReminderAlarm>>(plan => plan.Count == 2), Arg.Any<CancellationToken>());
	}
	#endregion

	#region Car Park Tests
	/// <summary>
	/// Verifies that leaving a car park ends the parking but offers nothing: no space on the street became free.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_LeftACarPark_ShouldClearTheCarAndOfferNothing()
	{
		var setup = Build(hasCar: true);
		setup.Settings.GetCarAsync().Returns(new ParkedCar(Spot, Saved, "Paid parking", string.Empty, 8, PlaceKind: ParkingPlaceKind.CarParkConfirmed));

		await setup.Handler.Handle(Drove(), CancellationToken.None);

		await setup.Settings.Received(1).LeaveCarAsync(Arg.Any<ParkedCar>());
		_ = setup.Availability.DidNotReceiveWithAnyArgs().ReportLeftAsync(default, default);
	}
	#endregion
}
