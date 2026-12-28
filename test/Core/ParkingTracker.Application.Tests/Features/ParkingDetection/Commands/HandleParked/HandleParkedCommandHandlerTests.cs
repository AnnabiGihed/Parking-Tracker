using NSubstitute;
using ParkingTracker.Application.Features.Availability.Abstractions;
using ParkingTracker.Application.Features.CarParks.Abstractions;
using ParkingTracker.Application.Features.CarSharing.Abstractions;
using ParkingTracker.Application.Features.CarSharing.Services;
using ParkingTracker.Application.Features.ClientConfig.Abstractions;
using ParkingTracker.Application.Features.ParkingDetection.Abstractions;
using ParkingTracker.Application.Features.ParkingDetection.Commands.HandleParked;
using ParkingTracker.Application.Features.ParkingDetection.Services.MoveCar;
using ParkingTracker.Application.Features.Shared.Abstractions;
using ParkingTracker.Application.Features.SpotDecisions.Queries.DecideSpot;
using ParkingTracker.Application.Features.SpotDecisions.Queries.FindFreeSpots;
using ParkingTracker.Application.Tests.Features.SpotDecisions.TestDoubles;
using ParkingTracker.Domain.Features.Cars.ValueObjects;
using ParkingTracker.Domain.Features.PaidHours.ValueObjects;
using ParkingTracker.Domain.Features.ParkingDetection.ValueObjects;
using ParkingTracker.Domain.Features.Shared.ValueObjects;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Decisions;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Reasons;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.ZoneReadings;
using ParkingTracker.Domain.Features.Zones.ValueObjects;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Surfaces;
using Pivot.Framework.Application.Abstractions.Messaging;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Application.Tests.Features.ParkingDetection.Commands.HandleParked;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : Unit tests for <see cref="HandleParkedCommandHandler"/>: the car is saved with the headline, one notification is sent
///              with the texts of the first version, the nearest free spot is added only when parking is not free in a known zone,
///              a failed decision still saves the car and says "can't verify", and with the app on screen nothing is sent.
/// </summary>
public sealed class HandleParkedCommandHandlerTests
{
	#region Static Instances
	/// <summary>
	/// Where the car stands in the tests.
	/// </summary>
	private static readonly GeoPoint Place = new(50.8265, 4.3650);

	/// <summary>
	/// The last fix before the signal was lost, 30 m from <see cref="Centre"/>.
	/// </summary>
	private static readonly GpsFix Loss = new(new GeoPoint(50.8270, 4.3650), 7, 4, new DateTimeOffset(2026, 12, 21, 10, 0, 0, TimeSpan.Zero));

	/// <summary>
	/// A published car park.
	/// </summary>
	private static readonly CarPark Centre = new(new GeoPoint(50.82727, 4.3650), "Centre", string.Empty, null, null, null, null, null);

	/// <summary>
	/// The English text of the reason the zone decisions of the tests carry.
	/// </summary>
	private const string DetailText = "The street list of your sector is not available.";

	/// <summary>
	/// A rule that is paid every day, whose tariff reads <c>€1,00/h · every day 09:00–21:00</c>.
	/// </summary>
	private static readonly ParkingRule HourlyRule = new(ZoneType.Payable, null, new HashSet<DayOfWeek>(Enum.GetValues<DayOfWeek>()), "09:00", "21:00", false, 1m, null, null, null);
	#endregion

	#region Test Infrastructure
	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 11-2026
	/// Purpose     : The handler over substitutes, with the clock of the tests, and the substitutes the assertions read.
	/// </summary>
	/// <param name="Handler">The handler.</param>
	/// <param name="Sender">The mediator substitute, which answers the decision and the search.</param>
	/// <param name="Settings">The settings substitute.</param>
	/// <param name="Notifier">The notifier substitute.</param>
	/// <param name="Visibility">The substitute that says whether the app is on screen; it says no.</param>
	/// <param name="Availability">The substitute for the sender of spot availability events.</param>
	/// <param name="Directory">The substitute for the list of car parks; it is empty.</param>
	/// <param name="Planner">The substitute for the planner of the alerts before the paid hours.</param>
	private sealed record Setup(HandleParkedCommandHandler Handler, ISender Sender, ISettingsStore Settings, INotifier Notifier, IAppVisibility Visibility, IAvailabilitySender Availability, ICarParkDirectory Directory, IMoveCarAlertPlanner Planner);

	/// <summary>
	/// Builds the handler and makes the decision query answer with the given decision.
	/// </summary>
	/// <param name="decision">The answer of the decision query.</param>
	/// <returns>The handler and its substitutes.</returns>
	private static Setup Build(SpotDecision decision)
	{
		var sender = Substitute.For<ISender>();
		sender.Send(Arg.Any<DecideSpotQuery>(), Arg.Any<CancellationToken>()).Returns(Result.Success(decision));
		sender.Send(Arg.Any<FindFreeSpotsQuery>(), Arg.Any<CancellationToken>()).Returns(Result.Success<IReadOnlyList<FreeSpot>>([]));
		var settings = Substitute.For<ISettingsStore>();
		var notifier = Substitute.For<INotifier>();
		var visibility = Substitute.For<IAppVisibility>();
		var availability = Substitute.For<IAvailabilitySender>();
		var directory = Substitute.For<ICarParkDirectory>();
		directory.CarParks.Returns([]);
		var planner = Substitute.For<IMoveCarAlertPlanner>();
		return new Setup(new HandleParkedCommandHandler(sender, settings, notifier, visibility, new FixedClock(), availability, directory, planner, new CarDecider(sender, Substitute.For<ICarShareStore>(), Substitute.For<ICarShareClient>(), Substitute.For<IClientConfigProvider>(), settings, TimeProvider.System), Substitute.For<ICarShareStore>()), sender, settings, notifier, visibility, availability, directory, planner);
	}

	/// <summary>
	/// Builds a decision in a known zone, so that the search for a free spot follows a paid answer.
	/// </summary>
	/// <param name="verdict">The verdict.</param>
	/// <param name="tariff">The rule whose tariff is shown, or <see langword="null"/>.</param>
	/// <returns>The decision.</returns>
	private static SpotDecision InZone(Verdict verdict, ParkingRule? tariff)
	{
		var surface = new ZoneSurface("1", "Avenue Louise", "Louizalaan", "IXELLES", 1, null, new SurfaceShape([]));
		return new SpotDecision(verdict, DecisionReason.Of(ReasonCode.SectorListUnavailable), [], tariff, new ZoneReading(surface, null, null), null);
	}
	#endregion

	#region Handle Tests
	/// <summary>
	/// Verifies that a detected car gets its alerts planned from the answer of its place, after it is saved.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_Parked_ShouldPlanTheAlertsFromTheAnswerAfterSavingTheCar()
	{
		var decision = InZone(Verdict.Pay, HourlyRule);
		var setup = Build(decision);

		await setup.Handler.Handle(new HandleParkedCommand(50.8270, 4.3650, 10), CancellationToken.None);

		Received.InOrder(() =>
		{
			_ = setup.Settings.SaveCarAsync(Arg.Any<ParkedCar>());
			_ = setup.Planner.PlanAsync(Arg.Any<ParkedCar>(), decision, Arg.Any<CancellationToken>());
		});
	}

	/// <summary>
	/// Verifies that a free answer saves the car and notifies with the explanation alone, without a tariff or a search.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_FreeSpot_ShouldSaveTheCarAndNotifyWithoutSearching()
	{
		var setup = Build(InZone(Verdict.Free, HourlyRule));

		var result = await setup.Handler.Handle(new HandleParkedCommand(Place.Latitude, Place.Longitude, 8), CancellationToken.None);

		result.IsSuccess.Should().BeTrue();
		result.Value.Should().Be(new ParkedOutcome("Free for you here", ParkedDelivery.Notified));
		await setup.Settings.Received(1).SaveCarAsync(new ParkedCar(Place, new FixedClock().GetLocalNow(), "Free for you here", string.Empty, 8));
		await setup.Notifier.Received(1).NotifyAsync("Free with your card", DetailText, Arg.Any<CancellationToken>());
		await setup.Sender.DidNotReceive().Send(Arg.Any<FindFreeSpotsQuery>(), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a paid answer in a zone adds the tariff and the nearest free spot, the distance rounded to whole metres.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_PaidSpotInZone_ShouldAddTariffAndNearestFreeSpot()
	{
		var setup = Build(InZone(Verdict.Pay, HourlyRule));
		setup.Sender.Send(Arg.Any<FindFreeSpotsQuery>(), Arg.Any<CancellationToken>())
			.Returns(Result.Success<IReadOnlyList<FreeSpot>>([new FreeSpot(Place, 149.5, "Rue X", "IXELLES", "Rue X 12-20")]));

		await setup.Handler.Handle(new HandleParkedCommand(Place.Latitude, Place.Longitude, 8), CancellationToken.None);

		await setup.Notifier.Received(1).NotifyAsync(
			"Pay: you parked in a pay zone",
			$"{DetailText} · €1,00/h · every day 09:00–21:00 · Nearest free spot for you: Rue X 12-20, 150 m.",
			Arg.Any<CancellationToken>());
		await setup.Sender.Received(1).Send(Arg.Is<FindFreeSpotsQuery>(query => query.Count == 1), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a failed search leaves only the suggestion out.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_SearchFails_ShouldNotifyWithoutSuggestion()
	{
		var setup = Build(InZone(Verdict.Pay, null));
		setup.Sender.Send(Arg.Any<FindFreeSpotsQuery>(), Arg.Any<CancellationToken>())
			.Returns(Result.Failure<IReadOnlyList<FreeSpot>>(AreaQueryStubs.Down));

		var result = await setup.Handler.Handle(new HandleParkedCommand(Place.Latitude, Place.Longitude, 8), CancellationToken.None);

		result.IsSuccess.Should().BeTrue();
		await setup.Notifier.Received(1).NotifyAsync("Pay: you parked in a pay zone", DetailText, Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that an uncertain answer without a zone gets the information icon and no search.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_CantVerify_ShouldUseInformationIconAndNotSearch()
	{
		var setup = Build(SpotDecision.CantVerify(DecisionReason.Of(ReasonCode.Offline)));

		await setup.Handler.Handle(new HandleParkedCommand(Place.Latitude, Place.Longitude, null), CancellationToken.None);

		await setup.Notifier.Received(1).NotifyAsync("Can't check right now", "No internet connection. The app only answers with live data.", Arg.Any<CancellationToken>());
		await setup.Sender.DidNotReceive().Send(Arg.Any<FindFreeSpotsQuery>(), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies the accuracy that goes to the decision: the device value up to 25 m, 10 m when none or zero.
	/// </summary>
	/// <param name="reported">The accuracy of the fix, or null.</param>
	/// <param name="expected">The accuracy the decision is asked with.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(8.0, 8.0)]
	[InlineData(60.0, 25.0)]
	[InlineData(0.0, 10.0)]
	[InlineData(null, 10.0)]
	public async Task Handle_Accuracy_ShouldBeLimitedLikeTheFirstVersion(double? reported, double expected)
	{
		var setup = Build(SpotDecision.CantVerify(DecisionReason.Of(ReasonCode.Offline)));

		await setup.Handler.Handle(new HandleParkedCommand(Place.Latitude, Place.Longitude, reported), CancellationToken.None);

		await setup.Sender.Received(1).Send(Arg.Is<DecideSpotQuery>(query => query.AccuracyMeters.Equals(expected)), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a failed decision still saves the car and sends the "can't verify" alert of the first version, and the
	/// command succeeds: the user is told that the spot could not be checked.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_DecisionFails_ShouldStillSaveTheCarAndNotifyCantVerify()
	{
		var setup = Build(SpotDecision.CantVerify(DecisionReason.Of(ReasonCode.Offline)));
		setup.Sender.Send(Arg.Any<DecideSpotQuery>(), Arg.Any<CancellationToken>()).Returns(Result.Failure<SpotDecision>(AreaQueryStubs.Down));

		var result = await setup.Handler.Handle(new HandleParkedCommand(Place.Latitude, Place.Longitude, 8), CancellationToken.None);

		result.IsSuccess.Should().BeTrue();
		result.Value.Headline.Should().Be("Can't verify right now");
		await setup.Settings.Received(1).SaveCarAsync(new ParkedCar(Place, new FixedClock().GetLocalNow(), "Can't verify right now", string.Empty, 8));
		await setup.Notifier.Received(1).NotifyAsync("Can't check right now", "Unexpected error.", Arg.Any<CancellationToken>());
		await setup.Sender.DidNotReceive().Send(Arg.Any<FindFreeSpotsQuery>(), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that the confirmed stop is offered to the availability sender with its place and accuracy, once.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_ConfirmedStop_ShouldOfferTheStopToTheAvailabilitySender()
	{
		var setup = Build(InZone(Verdict.Free, HourlyRule));

		await setup.Handler.Handle(new HandleParkedCommand(Place.Latitude, Place.Longitude, 8), CancellationToken.None);

		_ = setup.Availability.Received(1).ReportStopConfirmedAsync(Place, 8);
	}

	/// <summary>
	/// Verifies that a run that is repeated after a failed notification does not offer the same stop twice: the car is already saved at the place.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_RepeatedAfterNotificationFailure_ShouldOfferTheStopOnce()
	{
		var setup = Build(InZone(Verdict.Free, HourlyRule));
		var saved = new List<ParkedCar>();
		setup.Settings.GetCarAsync().Returns(_ => saved.Count == 0 ? null : saved[^1]);
		setup.Settings.SaveCarAsync(Arg.Do<ParkedCar>(saved.Add)).Returns(CarSaveOutcome.Saved);
		setup.Notifier.NotifyAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(
			_ => Task.FromException(new InvalidOperationException("Notification service down")),
			_ => Task.CompletedTask);
		var command = new HandleParkedCommand(Place.Latitude, Place.Longitude, 8);

		var first = () => setup.Handler.Handle(command, CancellationToken.None);
		await first.Should().ThrowAsync<InvalidOperationException>();
		await setup.Handler.Handle(command, CancellationToken.None);

		_ = setup.Availability.Received(1).ReportStopConfirmedAsync(Place, 8);
	}

	/// <summary>
	/// Verifies that a car saved by hand at the same place is not offered a second time by the detected stop, and that a stop at another place is.
	/// </summary>
	/// <param name="samePlace">Whether the car was saved by hand at the place of the stop.</param>
	/// <param name="expectedOffers">How many times the stop is offered.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(true, 0)]
	[InlineData(false, 1)]
	public async Task Handle_CarSavedByHandBefore_ShouldOfferTheStopOnlyAtAnotherPlace(bool samePlace, int expectedOffers)
	{
		var setup = Build(InZone(Verdict.Free, HourlyRule));
		var elsewhere = new GeoPoint(Place.Latitude + 0.01, Place.Longitude);
		setup.Settings.GetCarAsync().Returns(new ParkedCar(samePlace ? Place : elsewhere, new FixedClock().GetLocalNow(), "Parked", string.Empty));

		await setup.Handler.Handle(new HandleParkedCommand(Place.Latitude, Place.Longitude, 8), CancellationToken.None);

		_ = setup.Availability.Received(expectedOffers).ReportStopConfirmedAsync(Arg.Any<GeoPoint>(), Arg.Any<double?>());
	}

	/// <summary>
	/// Verifies that with the app on screen the car is saved, no notification is sent and no free spot is searched, and that the
	/// outcome tells the caller to show the message and check the place itself.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_AppOnScreen_ShouldSaveTheCarAndSendNoNotification()
	{
		var setup = Build(InZone(Verdict.Pay, HourlyRule));
		setup.Visibility.IsVisible.Returns(true);

		var result = await setup.Handler.Handle(new HandleParkedCommand(Place.Latitude, Place.Longitude, 8), CancellationToken.None);

		result.Value.Should().Be(new ParkedOutcome("Paid parking", ParkedDelivery.OnScreen));
		await setup.Settings.Received(1).SaveCarAsync(new ParkedCar(Place, new FixedClock().GetLocalNow(), "Paid parking", string.Empty, 8));
		await setup.Notifier.DidNotReceiveWithAnyArgs().NotifyAsync(default!, default!, default);
		await setup.Sender.DidNotReceive().Send(Arg.Any<FindFreeSpotsQuery>(), Arg.Any<CancellationToken>());
	}
	#endregion

	#region Car Park Tests
	/// <summary>
	/// Verifies that a signal lost near a car park saves the car there as a guess, says so with the rules of the street, and shares nothing.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_SignalLostNearACarPark_ShouldSaveAGuessAndKeepTheStreetRules()
	{
		var setup = Build(InZone(Verdict.Free, HourlyRule));
		setup.Directory.CarParks.Returns([Centre]);

		var result = await setup.Handler.Handle(new HandleParkedCommand(Place.Latitude, Place.Longitude, 20, Loss), CancellationToken.None);

		result.Value.CarPark.Should().Be(new CarParkGuess(Loss, "Centre"));
		await setup.Settings.Received(1).SaveCarAsync(new ParkedCar(Loss.Point, new FixedClock().GetLocalNow(), "Free for you here", "Centre", 7, PlaceKind: ParkingPlaceKind.CarParkGuessed));
		await setup.Sender.Received(1).Send(new DecideSpotQuery(Loss.Point.Latitude, Loss.Point.Longitude, 7), Arg.Any<CancellationToken>());
		await setup.Notifier.Received(1).NotifyAsync("Parked, probably in car park Centre", $"If you are on the street: Free with your card. {DetailText}", Arg.Any<CancellationToken>());
		_ = setup.Availability.DidNotReceiveWithAnyArgs().ReportStopConfirmedAsync(default, default);
	}

	/// <summary>
	/// Verifies that a lost signal without a list of car parks is handled as a parking on the street.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_SignalLostWithoutAList_ShouldSaveTheReportedPlace()
	{
		var setup = Build(InZone(Verdict.Free, HourlyRule));

		var result = await setup.Handler.Handle(new HandleParkedCommand(Place.Latitude, Place.Longitude, 8, Loss), CancellationToken.None);

		result.Value.CarPark.Should().BeNull();
		await setup.Settings.Received(1).SaveCarAsync(new ParkedCar(Place, new FixedClock().GetLocalNow(), "Free for you here", string.Empty, 8));
		_ = setup.Availability.Received(1).ReportStopConfirmedAsync(Place, 8);
	}
	#endregion
}
