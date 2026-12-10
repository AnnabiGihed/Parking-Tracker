using NSubstitute;
using ParkingTracker.Application.Features.ParkingDetection.Abstractions;
using ParkingTracker.Application.Features.ParkingDetection.Commands.HandleDroveAway;
using ParkingTracker.Application.Features.Shared.Abstractions;
using ParkingTracker.Application.Resources;
using ParkingTracker.Domain.Features.Cars.ValueObjects;
using ParkingTracker.Domain.Features.ParkingDetection.ValueObjects;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;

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
	private sealed record Setup(HandleDroveAwayCommandHandler Handler, ISettingsStore Settings, IAlarmScheduler Alarms, INotifier Notifier);

	/// <summary>
	/// Builds the handler with a saved car, or none.
	/// </summary>
	/// <param name="hasCar">Whether a car is saved.</param>
	/// <param name="visible">Whether the app is on screen.</param>
	/// <returns>The handler and its substitutes.</returns>
	private static Setup Build(bool hasCar, bool visible = false)
	{
		var settings = Substitute.For<ISettingsStore>();
		settings.GetCarAsync().Returns(hasCar ? new ParkedCar(Spot, Saved, "Paid parking", string.Empty) : null);
		var alarms = Substitute.For<IAlarmScheduler>();
		var notifier = Substitute.For<INotifier>();
		var visibility = Substitute.For<IAppVisibility>();
		visibility.IsVisible.Returns(visible);
		return new Setup(new HandleDroveAwayCommandHandler(settings, alarms, notifier, visibility), settings, alarms, notifier);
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
		await setup.Settings.Received(1).ClearCarAsync();
		await setup.Settings.Received(1).ClearTimerAsync();
		await setup.Alarms.Received(1).CancelAsync(Arg.Any<CancellationToken>());
		await setup.Notifier.Received(1).NotifyDepartureAsync(CarTexts.DroveAwayTitle, CarTexts.DroveAwayBody, Arg.Any<CancellationToken>());
		await setup.Notifier.DidNotReceiveWithAnyArgs().NotifyAsync(default!, default!, default);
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
		await setup.Settings.Received(1).ClearCarAsync();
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
		setup.Alarms.CancelAsync(Arg.Any<CancellationToken>()).Returns(_ => Task.FromException(new InvalidOperationException("Alarm service down")));

		var act = () => setup.Handler.Handle(Drove(), CancellationToken.None);

		await act.Should().ThrowAsync<InvalidOperationException>();
		await setup.Settings.DidNotReceive().ClearCarAsync();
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
		await setup.Settings.DidNotReceive().ClearCarAsync();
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
		await setup.Settings.DidNotReceive().ClearCarAsync();
		await setup.Settings.DidNotReceive().ClearTimerAsync();
		await setup.Alarms.DidNotReceiveWithAnyArgs().CancelAsync(default);
		await setup.Notifier.DidNotReceiveWithAnyArgs().NotifyAsync(default!, default!, default);
		await setup.Notifier.DidNotReceiveWithAnyArgs().NotifyDepartureAsync(default!, default!, default);
	}
	#endregion
}
