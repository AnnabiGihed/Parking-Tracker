using NSubstitute;
using ParkingTracker.Application.Features.Availability.Abstractions;
using ParkingTracker.Application.Features.CarParks.Abstractions;
using ParkingTracker.Application.Features.CarSharing.Abstractions;
using ParkingTracker.Application.Features.ParkingDetection.Abstractions;
using ParkingTracker.Application.Features.ParkingDetection.Commands.HandleParked;
using ParkingTracker.Application.Features.ParkingDetection.Services.MoveCar;
using ParkingTracker.Application.Features.Shared.Abstractions;
using ParkingTracker.Application.Features.SpotDecisions.Queries.DecideSpot;
using ParkingTracker.Application.Features.SpotDecisions.Queries.FindFreeSpots;
using ParkingTracker.Application.Resources;
using ParkingTracker.Application.Tests.Features.CarSharing;
using ParkingTracker.Application.Tests.Features.SpotDecisions.TestDoubles;
using ParkingTracker.Domain.Features.Cars.ValueObjects;
using ParkingTracker.Domain.Features.ParkingDetection.ValueObjects;
using ParkingTracker.Domain.Features.Shared.ValueObjects;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Decisions;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Reasons;
using Pivot.Framework.Application.Abstractions.Messaging;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Application.Tests.Features.ParkingDetection.Commands.HandleParked;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="HandleParkedCommandHandler"/> while the car is shared: which phone saves a stop by itself, a stop the
///              other phone saved, the second person's own path and a save that sharing dropped.
/// </summary>
public sealed class HandleParkedSharedCarTests
{
	#region Static Instances
	/// <summary>
	/// Where the stop is.
	/// </summary>
	private static readonly GeoPoint Place = new(50.8265, 4.3650);

	/// <summary>
	/// The moment of <see cref="FixedClock"/>.
	/// </summary>
	private static readonly DateTimeOffset Now = new FixedClock().GetUtcNow();
	#endregion

	#region Fields
	/// <summary>
	/// Says whether the app is on screen; it is not unless a test says so.
	/// </summary>
	private readonly IAppVisibility visibility = Substitute.For<IAppVisibility>();

	/// <summary>
	/// The mediator substitute.
	/// </summary>
	private readonly ISender sender = Substitute.For<ISender>();

	/// <summary>
	/// The settings substitute.
	/// </summary>
	private readonly ISettingsStore settings = Substitute.For<ISettingsStore>();

	/// <summary>
	/// The notifier substitute.
	/// </summary>
	private readonly INotifier notifier = Substitute.For<INotifier>();

	/// <summary>
	/// The planner substitute.
	/// </summary>
	private readonly IMoveCarAlertPlanner planner = Substitute.For<IMoveCarAlertPlanner>();
	#endregion

	#region Handle Tests
	/// <summary>
	/// Verifies that a lost car is told once: not by a notification when the open screen already said it, and never again afterwards.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	/// <param name="visible">Whether the app is on screen.</param>
	/// <param name="untold">Whether no screen has said it yet.</param>
	/// <param name="notified">How often the notification is sent.</param>
	[Theory]
	[InlineData(true, false, 0)]
	[InlineData(true, true, 1)]
	[InlineData(false, false, 1)]
	[InlineData(false, true, 1)]
	public async Task Handle_SaveDroppedBySharing_ShouldTellItOnce(bool visible, bool untold, int notified)
	{
		visibility.IsVisible.Returns(visible);
		settings.SaveCarAsync(Arg.Any<ParkedCar>()).Returns(CarSaveOutcome.DroppedBySharing);
		sender.Send(Arg.Any<DecideSpotQuery>(), Arg.Any<CancellationToken>()).Returns(Result.Success(SpotDecision.CantVerify(DecisionReason.Of(ReasonCode.UnexpectedError))));
		var setup = new SharedCarSetup(CarShareRole.None, settings, sender, new FixedClock());
		setup.Store.TakeDroppedChange().Returns(untold);

		_ = await HandleAsync(setup, VehicleKind.Car, null);

		setup.Store.Received(1).TakeDroppedChange();
		await notifier.Received(notified).NotifyAsync(CarTexts.NotSavedTitle, CarTexts.NotSavedBody, Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that with the side never read the stop is saved and told, without asking about the shared car.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	/// <param name="vehicle">The vehicle of the trip.</param>
	[Theory]
	[InlineData(VehicleKind.Unknown)]
	[InlineData(VehicleKind.Other)]
	public async Task Handle_SideNeverRead_ShouldSaveAsWithoutSharing(VehicleKind vehicle)
	{
		sender.Send(Arg.Any<DecideSpotQuery>(), Arg.Any<CancellationToken>()).Returns(Result.Success(SpotDecision.CantVerify(DecisionReason.Of(ReasonCode.UnexpectedError))));

		var result = await HandleAsync(null, vehicle);

		result.Delivery.Should().Be(ParkedDelivery.Notified);
		await settings.Received(1).SaveCarAsync(Arg.Any<ParkedCar>());
		await notifier.DidNotReceive().NotifyAsync(CarTexts.SharedParkedTitle, Arg.Any<string>(), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a trip in another vehicle saves and says nothing.
	/// </summary>
	/// <param name="role">The side.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(CarShareRole.Owner)]
	[InlineData(CarShareRole.Member)]
	public async Task Handle_SharedOtherVehicle_ShouldDoNothing(CarShareRole role)
	{
		var result = await HandleAsync(role, VehicleKind.Other);

		result.Delivery.Should().Be(ParkedDelivery.NotSaved);
		await settings.DidNotReceiveWithAnyArgs().SaveCarAsync(default!);
		await notifier.DidNotReceiveWithAnyArgs().NotifyAsync(default!, default!, default);
	}

	/// <summary>
	/// Verifies that a trip in an unknown vehicle saves nothing and asks the driver.
	/// </summary>
	/// <param name="role">The side.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(CarShareRole.Owner)]
	[InlineData(CarShareRole.Member)]
	public async Task Handle_SharedUnknownVehicle_ShouldAskInsteadOfSaving(CarShareRole role)
	{
		var result = await HandleAsync(role, VehicleKind.Unknown);

		result.Delivery.Should().Be(ParkedDelivery.NotSaved);
		await settings.DidNotReceiveWithAnyArgs().SaveCarAsync(default!);
		await notifier.Received(1).NotifyAsync(CarTexts.SharedParkedTitle, CarTexts.SharedParkedBody, Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a stop the other phone saved after this trip began is left alone, and only its alerts are planned.
	/// </summary>
	/// <param name="entryMinutesAgo">When the driver got in, or <see langword="null"/> when unknown.</param>
	/// <param name="savedMinutesAgo">When the other phone saved.</param>
	/// <param name="metres">How far from this stop.</param>
	/// <param name="isSameStop">Whether it counts as the same stop.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(30, 20, 100, true)]
	[InlineData(30, 40, 100, false)]
	[InlineData(null, 9, 100, true)]
	[InlineData(null, 11, 100, false)]
	[InlineData(30, 20, 200, false)]
	public async Task Handle_SharedStopSavedByTheOtherPhone_ShouldOnlyPlanAlerts(int? entryMinutesAgo, int savedMinutesAgo, int metres, bool isSameStop)
	{
		var stored = new ParkedCar(new GeoPoint(Place.Latitude + (metres / 111_195d), Place.Longitude), Now.AddMinutes(-savedMinutesAgo), string.Empty, string.Empty);
		settings.GetCarAsync().Returns(stored);
		sender.Send(Arg.Any<DecideSpotQuery>(), Arg.Any<CancellationToken>()).Returns(Result.Success(SpotDecision.CantVerify(DecisionReason.Of(ReasonCode.UnexpectedError))));

		var result = await HandleAsync(CarShareRole.Owner, VehicleKind.Car, entryMinutesAgo is { } minutes ? Now.AddMinutes(-minutes) : null);

		(result.Delivery == ParkedDelivery.SavedByOther).Should().Be(isSameStop);
		await planner.Received(isSameStop ? 1 : 0).ReplanAsync(stored, Arg.Any<CancellationToken>());
		await settings.Received(isSameStop ? 0 : 1).SaveCarAsync(Arg.Any<ParkedCar>());
	}

	/// <summary>
	/// Verifies that the second person's phone saves the car before the server is asked about it, keeps no headline, and searches no
	/// free spot with its own card.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_MemberInTheCar_ShouldSaveThenAskAndSuggestNoSpot()
	{
		var setup = new SharedCarSetup(CarShareRole.Member, settings, sender, new FixedClock());
		setup.Client.GetAnswerAsync(Arg.Any<CancellationToken>()).Returns(Result.Success(new CarAnswer(Now, Verdict.Pay, null, null, [])));

		var result = await HandleAsync(setup, VehicleKind.Car, null);

		result.Delivery.Should().Be(ParkedDelivery.Notified);
		Received.InOrder(() =>
		{
			_ = settings.SaveCarAsync(Arg.Is<ParkedCar>(car => car.Status.Length == 0));
			_ = setup.Client.GetAnswerAsync(Arg.Any<CancellationToken>());
		});
		await sender.DidNotReceive().Send(Arg.Any<DecideSpotQuery>(), Arg.Any<CancellationToken>());
		await sender.DidNotReceive().Send(Arg.Any<FindFreeSpotsQuery>(), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a save that a change of sharing dropped plans and announces nothing about the place, and says it was not saved.
	/// </summary>
	/// <param name="role">The side.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(CarShareRole.None)]
	[InlineData(CarShareRole.Member)]
	public async Task Handle_SaveDroppedBySharing_ShouldSayNotSaved(CarShareRole role)
	{
		settings.SaveCarAsync(Arg.Any<ParkedCar>()).Returns(CarSaveOutcome.DroppedBySharing);
		sender.Send(Arg.Any<DecideSpotQuery>(), Arg.Any<CancellationToken>()).Returns(Result.Success(SpotDecision.Create(Verdict.Pay, DecisionReason.Of(ReasonCode.PayZone, ReasonArgument.Raw("a"), ReasonArgument.Raw("b")))));

		var result = await HandleAsync(role, VehicleKind.Car);

		result.Delivery.Should().Be(ParkedDelivery.NotSaved);
		await planner.DidNotReceiveWithAnyArgs().PlanAsync(default!, default!, default);
		await notifier.Received(1).NotifyAsync(CarTexts.NotSavedTitle, CarTexts.NotSavedBody, Arg.Any<CancellationToken>());
		await notifier.ReceivedWithAnyArgs(1).NotifyAsync(default!, default!, default);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Handles a stop of one side.
	/// </summary>
	/// <param name="role">The side.</param>
	/// <param name="vehicle">The vehicle of the trip.</param>
	/// <param name="enteredAt">When the driver got in.</param>
	/// <returns>A task with the outcome.</returns>
	private Task<ParkedOutcome> HandleAsync(CarShareRole? role, VehicleKind vehicle, DateTimeOffset? enteredAt = null)
	{
		return HandleAsync(new SharedCarSetup(role, settings, sender, new FixedClock()), vehicle, enteredAt);
	}

	/// <summary>
	/// Handles a stop.
	/// </summary>
	/// <param name="setup">The decider of the side.</param>
	/// <param name="vehicle">The vehicle of the trip.</param>
	/// <param name="enteredAt">When the driver got in.</param>
	/// <returns>A task with the outcome.</returns>
	private async Task<ParkedOutcome> HandleAsync(SharedCarSetup setup, VehicleKind vehicle, DateTimeOffset? enteredAt)
	{
		var directory = Substitute.For<ICarParkDirectory>();
		directory.CarParks.Returns([]);
		var handler = new HandleParkedCommandHandler(sender, settings, notifier, visibility, new FixedClock(), Substitute.For<IAvailabilitySender>(), directory, planner, setup.Decider, setup.Store);
		var result = await handler.Handle(new HandleParkedCommand(Place.Latitude, Place.Longitude, 10, null, vehicle, enteredAt), CancellationToken.None).ConfigureAwait(false);
		return result.Value;
	}
	#endregion
}
