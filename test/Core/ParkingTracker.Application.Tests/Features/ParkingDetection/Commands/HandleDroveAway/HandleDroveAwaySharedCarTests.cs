using NSubstitute;
using ParkingTracker.Application.Features.Availability.Abstractions;
using ParkingTracker.Application.Features.CarSharing.Abstractions;
using ParkingTracker.Application.Features.ParkingDetection.Abstractions;
using ParkingTracker.Application.Features.ParkingDetection.Commands.HandleDroveAway;
using ParkingTracker.Application.Features.ParkingDetection.Services;
using ParkingTracker.Application.Features.ParkingDetection.Services.MoveCar;
using ParkingTracker.Application.Features.Shared.Abstractions;
using ParkingTracker.Application.Tests.Features.CarSharing;
using ParkingTracker.Domain.Features.Cars.ValueObjects;
using ParkingTracker.Domain.Features.ParkingDetection.ValueObjects;
using ParkingTracker.Domain.Features.Shared.ValueObjects;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using Pivot.Framework.Application.Abstractions.Messaging;

namespace ParkingTracker.Application.Tests.Features.ParkingDetection.Commands.HandleDroveAway;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="HandleDroveAwayCommandHandler"/> while the car is shared: which phone clears it, and when a departure
///              is told and reported.
/// </summary>
public sealed class HandleDroveAwaySharedCarTests
{
	#region Static Instances
	/// <summary>
	/// When the car was saved.
	/// </summary>
	private static readonly DateTimeOffset Saved = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);

	/// <summary>
	/// Where the car stands.
	/// </summary>
	private static readonly GeoPoint Spot = new(50.8265, 4.3650);

	/// <summary>
	/// A fix at vehicle speed after the user entered the vehicle.
	/// </summary>
	private static readonly GpsFix Driving = new(Spot, 8, 9, Saved.AddMinutes(6));
	#endregion

	#region Fields
	/// <summary>
	/// The side of the phone; a test sets <see langword="null"/> for one that was never read.
	/// </summary>
	private CarShareRole? role = CarShareRole.Owner;

	/// <summary>
	/// When the car that is read after the side was parked; the same car unless a test says otherwise.
	/// </summary>
	private DateTimeOffset sharedParkedAt = Saved;

	/// <summary>
	/// The settings substitute.
	/// </summary>
	private readonly ISettingsStore settings = Substitute.For<ISettingsStore>();

	/// <summary>
	/// The notifier substitute.
	/// </summary>
	private readonly INotifier notifier = Substitute.For<INotifier>();

	/// <summary>
	/// The substitute for the sender of spot availability events.
	/// </summary>
	private readonly IAvailabilitySender availability = Substitute.For<IAvailabilitySender>();
	#endregion

	#region Handle Tests
	/// <summary>
	/// Verifies that a side that was never read changes nothing: the car is cleared and the departure told as without sharing.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_SideNeverRead_ShouldClearAndTellAsWithoutSharing()
	{
		role = null;

		var outcome = await HandleAsync(VehicleKind.Unknown, CarLeaveOutcome.Pending);

		outcome.Should().Be(DroveAwayOutcome.Notified);
		await settings.Received(1).LeaveCarAsync(Arg.Any<ParkedCar>());
	}

	/// <summary>
	/// Verifies that only a trip that started at the shared car clears it.
	/// </summary>
	/// <param name="vehicle">The vehicle of the trip.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(VehicleKind.Other)]
	[InlineData(VehicleKind.Unknown)]
	public async Task Handle_SharedOtherOrUnknownVehicle_ShouldLeaveTheCar(VehicleKind vehicle)
	{
		var outcome = await HandleAsync(vehicle, CarLeaveOutcome.Removed);

		outcome.Should().Be(DroveAwayOutcome.StillParked);
		await settings.DidNotReceiveWithAnyArgs().LeaveCarAsync(default!);
	}

	/// <summary>
	/// Verifies that a departure from the own car does not clear the shared car that takes its place when the phone learns its side.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_CarReplacedWhileAskingTheSide_ShouldLeaveTheSharedCar()
	{
		sharedParkedAt = Saved.AddHours(-1);

		var outcome = await HandleAsync(VehicleKind.Car, CarLeaveOutcome.Removed);

		outcome.Should().Be(DroveAwayOutcome.StillParked);
		await settings.DidNotReceiveWithAnyArgs().LeaveCarAsync(default!);
	}

	/// <summary>
	/// Verifies that a departure of a shared car is told and reported only when the server confirmed the removal.
	/// </summary>
	/// <param name="left">What became of the car.</param>
	/// <param name="expected">The outcome of the command.</param>
	/// <param name="told">How often the departure is told and reported.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(CarLeaveOutcome.Removed, DroveAwayOutcome.Notified, 1)]
	[InlineData(CarLeaveOutcome.Pending, DroveAwayOutcome.Cleared, 0)]
	[InlineData(CarLeaveOutcome.AlreadyGone, DroveAwayOutcome.StillParked, 0)]
	[InlineData(CarLeaveOutcome.NewerCar, DroveAwayOutcome.StillParked, 0)]
	public async Task Handle_SharedInTheCar_ShouldTellOnlyARemoval(CarLeaveOutcome left, DroveAwayOutcome expected, int told)
	{
		var outcome = await HandleAsync(VehicleKind.Car, left);

		outcome.Should().Be(expected);
		await notifier.Received(told).NotifyDepartureAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
		await availability.ReceivedWithAnyArgs(told).ReportLeftAsync(default!, default);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Handles a departure from a shared car.
	/// </summary>
	/// <param name="vehicle">The vehicle of the trip.</param>
	/// <param name="left">What the store does with the car.</param>
	/// <returns>A task with the outcome.</returns>
	private async Task<DroveAwayOutcome> HandleAsync(VehicleKind vehicle, CarLeaveOutcome left)
	{
		settings.GetCarAsync().Returns(new ParkedCar(Spot, Saved, string.Empty, string.Empty, 8), new ParkedCar(Spot, sharedParkedAt, string.Empty, string.Empty, 8));
		settings.LeaveCarAsync(Arg.Any<ParkedCar>()).Returns(left);
		var alarms = Substitute.For<IAlarmScheduler>();
		var setup = new SharedCarSetup(role, settings, Substitute.For<ISender>(), TimeProvider.System);
		var handler = new HandleDroveAwayCommandHandler(settings, alarms, notifier, Substitute.For<IAppVisibility>(), availability, Substitute.For<IMoveCarAlertPlanner>(), new TimerRestorer(settings, alarms, TimeProvider.System), setup.Decider);
		var result = await handler.Handle(new HandleDroveAwayCommand(Saved.AddMinutes(5), null, Driving, Driving, vehicle), CancellationToken.None).ConfigureAwait(false);
		return result.Value;
	}
	#endregion
}
