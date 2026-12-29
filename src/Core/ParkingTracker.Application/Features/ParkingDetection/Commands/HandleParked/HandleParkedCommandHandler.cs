using System.Globalization;
using ParkingTracker.Application.Features.Availability.Abstractions;
using ParkingTracker.Application.Features.CarParks.Abstractions;
using ParkingTracker.Application.Features.CarParks.Texts;
using ParkingTracker.Application.Features.CarSharing.Abstractions;
using ParkingTracker.Application.Features.CarSharing.Services;
using ParkingTracker.Application.Features.ParkingDetection.Abstractions;
using ParkingTracker.Application.Features.ParkingDetection.Services.MoveCar;
using ParkingTracker.Application.Features.Shared.Abstractions;
using ParkingTracker.Application.Features.SpotDecisions.Queries.DecideSpot;
using ParkingTracker.Application.Features.SpotDecisions.Queries.FindFreeSpots;
using ParkingTracker.Application.Features.SpotDecisions.Texts;
using ParkingTracker.Application.Resources;
using ParkingTracker.Domain.Features.Cars.ValueObjects;
using ParkingTracker.Domain.Features.ParkingDetection.Services;
using ParkingTracker.Domain.Features.ParkingDetection.ValueObjects;
using ParkingTracker.Domain.Features.Shared.Services.Geo;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using ParkingTracker.Domain.Features.SpotDecisions.Services.Deciders;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Decisions;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Reasons;
using Pivot.Framework.Application.Abstractions.Messaging;
using Pivot.Framework.Application.Abstractions.Messaging.Commands;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Application.Features.ParkingDetection.Commands.HandleParked;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : Handles <see cref="HandleParkedCommand"/> as the first version of the app did when it noticed parking: decides the
///              spot, saves the car with the headline of the answer, and notifies the verdict first, in the words of the banner
///              (<see cref="DecisionTextFormatter.AlertTitle"/>), with the explanation, the tariff and, when parking is not free in a
///              known zone, the nearest free spot. With the app on screen it sends no notification and reports
///              <see cref="ParkedDelivery.OnScreen"/>, so that the screen shows a message and checks the place. A failed search for a
///              free spot only leaves the suggestion out; a failed decision (broken reference data) becomes the answer "can't verify",
///              which is saved and notified like any other, because the user must be told. The confirmed stop is also offered to the
///              availability sender (ADR-0045), once per stop: a run repeated after a failed notification finds the car already saved
///              at the place and offers nothing, and the sender never waits and never fails. When the signal was lost near a published
///              car park, the car is saved there as probably in it (ADR-0055): the alert says so and keeps the rules of the street, and
///              nothing is offered to the availability sender, because no space on the street was taken. The alerts before the paid
///              hours are planned from the same answer (ADR-0056). While the car is shared (ADR-0058), a phone saves by itself only after
///              a trip that started at the car, asks the driver when it cannot tell, and leaves a stop the other phone already saved;
///              the second person's phone saves first, asks the server, and suggests no free spot. A save that a change of sharing
///              dropped is announced as not saved. With the side never read the stop is saved as without sharing, but a place that only the card of
///              this account makes free is not announced as free.
/// </summary>
public sealed class HandleParkedCommandHandler : ICommandHandler<HandleParkedCommand, ParkedOutcome>
{
	#region Constants
	/// <summary>
	/// The accuracy used when the device reported none or zero, as the first version of the app did.
	/// </summary>
	private const double DefaultAccuracyMetres = 10;

	/// <summary>
	/// How many spots the search for a free spot asks for: the nearest one.
	/// </summary>
	private const int NearestSpotCount = 1;

	/// <summary>
	/// How near a car that the other phone saved must be to count as the same stop, in metres.
	/// </summary>
	private const double SameStopMetres = 150;
	#endregion

	#region Static Instances
	/// <summary>
	/// How old a car that the other phone saved may be to count as the same stop when the start of the trip is unknown.
	/// </summary>
	private static readonly TimeSpan SameStopWindow = TimeSpan.FromMinutes(10);
	#endregion

	#region Fields
	/// <summary>
	/// Holds whether a lost change was already told.
	/// </summary>
	private readonly ICarShareStore shares;

	/// <summary>
	/// Decides about the parked car.
	/// </summary>
	private readonly ICarDecider decider;

	/// <summary>
	/// Sends the spot decision and the free-spot search.
	/// </summary>
	private readonly ISender sender;

	/// <summary>
	/// The saved settings, where the parked car goes.
	/// </summary>
	private readonly ISettingsStore settings;

	/// <summary>
	/// Shows the alert.
	/// </summary>
	private readonly INotifier notifier;

	/// <summary>
	/// Tells whether the app is on screen, in which case no notification is sent.
	/// </summary>
	private readonly IAppVisibility visibility;

	/// <summary>
	/// Clock that stamps the saved car.
	/// </summary>
	private readonly TimeProvider clock;

	/// <summary>
	/// Shares the confirmed stop when the driver switched sharing on.
	/// </summary>
	private readonly IAvailabilitySender availability;

	/// <summary>
	/// The published car parks, read beforehand.
	/// </summary>
	private readonly ICarParkDirectory directory;

	/// <summary>
	/// Plans the alerts before the paid hours.
	/// </summary>
	private readonly IMoveCarAlertPlanner planner;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="HandleParkedCommandHandler"/> class.
	/// </summary>
	/// <param name="sender">Sends the spot decision and the free-spot search.</param>
	/// <param name="settings">The saved settings, where the parked car goes.</param>
	/// <param name="notifier">Shows the alert.</param>
	/// <param name="visibility">Tells whether the app is on screen, in which case no notification is sent.</param>
	/// <param name="clock">Clock that stamps the saved car.</param>
	/// <param name="availability">Shares the confirmed stop when the driver switched sharing on.</param>
	/// <param name="directory">The published car parks, read beforehand.</param>
	/// <param name="planner">Plans the alerts before the paid hours.</param>
	/// <param name="decider">Says whose car it is and decides about it.</param>
	/// <param name="shares">Holds whether a lost change was already told.</param>
	public HandleParkedCommandHandler(ISender sender, ISettingsStore settings, INotifier notifier, IAppVisibility visibility, TimeProvider clock, IAvailabilitySender availability, ICarParkDirectory directory, IMoveCarAlertPlanner planner, ICarDecider decider, ICarShareStore shares)
	{
		this.shares = shares;
		this.decider = decider;
		this.sender = sender;
		this.settings = settings;
		this.notifier = notifier;
		this.visibility = visibility;
		this.clock = clock;
		this.availability = availability;
		this.directory = directory;
		this.planner = planner;
	}
	#endregion

	#region Public Methods
	/// <inheritdoc />
	public async Task<Result<ParkedOutcome>> Handle(HandleParkedCommand request, CancellationToken cancellationToken)
	{
		var guess = CarParkRule.Guess(request.LastFixBeforeLoss, directory.CarParks);
		var place = guess?.Place.Point ?? new GeoPoint(request.Latitude, request.Longitude);
		var accuracyMetres = guess?.Place.AccuracyMetres ?? request.AccuracyMeters;
		var accuracy = accuracyMetres is > 0 ? Math.Min(accuracyMetres.Value, SpotDecider.MaxGpsAccuracyMetres) : DefaultAccuracyMetres;

		// A side that was never read is no share: the stop is saved as without it. Only a place that the card of this account alone makes free is
		// not announced as free (see CarDecider).
		var role = await decider.ReadRoleAsync(cancellationToken).ConfigureAwait(false);
		if (role is CarShareRole.Owner or CarShareRole.Member && await LeaveToSharingAsync(request, place, cancellationToken).ConfigureAwait(false) is { } left)
		{
			return Result.Success(new ParkedOutcome(string.Empty, left));
		}

		var alreadySaved = await settings.GetCarAsync().ConfigureAwait(false) is { } saved && saved.Point == place;
		var usesOwnCard = role != CarShareRole.Member;
		var culture = CultureInfo.CurrentUICulture;
		var newCar = CreateCar(place, string.Empty, accuracyMetres, guess);
		if (await SaveAndDecideAsync(newCar, accuracy, usesOwnCard, culture, cancellationToken).ConfigureAwait(false) is not var (car, decision))
		{
			return Result.Success(new ParkedOutcome(string.Empty, ParkedDelivery.NotSaved));
		}

		var headline = DecisionTextFormatter.Headline(decision, culture);
		await planner.PlanAsync(car, decision, cancellationToken).ConfigureAwait(false);
		if (!alreadySaved && guess is null)
		{
			_ = availability.ReportStopConfirmedAsync(place, accuracyMetres);
		}

		if (visibility.IsVisible)
		{
			return Result.Success(new ParkedOutcome(headline, ParkedDelivery.OnScreen, guess));
		}

		var body = await BuildBodyAsync(decision, place, usesOwnCard, culture, cancellationToken).ConfigureAwait(false);
		var title = DecisionTextFormatter.AlertTitle(decision, culture);
		if (guess is not null)
		{
			body = CarParkTextFormatter.OnlyOnStreet($"{title}. {body}");
			title = CarParkTextFormatter.ProbablyParked(guess.Name);
		}

		await notifier.NotifyAsync(title, body, cancellationToken).ConfigureAwait(false);
		return Result.Success(new ParkedOutcome(headline, ParkedDelivery.Notified, guess));
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Builds the car to save.
	/// </summary>
	/// <param name="place">Where the car stands.</param>
	/// <param name="headline">The headline of the answer.</param>
	/// <param name="accuracyMetres">The accuracy of the place in metres, or <see langword="null"/> when the device reported none.</param>
	/// <param name="guess">The car park the car is thought to be in, or <see langword="null"/> on the street.</param>
	/// <returns>The car, parked now.</returns>
	private ParkedCar CreateCar(GeoPoint place, string headline, double? accuracyMetres, CarParkGuess? guess)
	{
		return new ParkedCar(place, clock.GetLocalNow(), headline, guess?.Name ?? string.Empty, accuracyMetres, PlaceKind: guess is null ? ParkingPlaceKind.Street : ParkingPlaceKind.CarParkGuessed);
	}

	/// <summary>
	/// While the car is shared, leaves alone a stop that the other phone saved, and a stop of a trip that did not start at the car.
	/// </summary>
	/// <param name="request">The stop.</param>
	/// <param name="place">Where the car would be saved.</param>
	/// <param name="cancellationToken">Cancels the work.</param>
	/// <returns>A task with what became of the stop, or <see langword="null"/> when this phone saves it.</returns>
	private async Task<ParkedDelivery?> LeaveToSharingAsync(HandleParkedCommand request, GeoPoint place, CancellationToken cancellationToken)
	{
		var since = request.VehicleEnteredAt ?? (clock.GetUtcNow() - SameStopWindow);
		if (await settings.GetCarOrNoneAsync().ConfigureAwait(false) is { } stored && stored.Time > since && GeoMath.Distance(stored.Point, place) <= SameStopMetres)
		{
			await planner.ReplanAsync(stored, cancellationToken).ConfigureAwait(false);
			return ParkedDelivery.SavedByOther;
		}

		if (request.Vehicle == VehicleKind.Car)
		{
			return null;
		}

		if (request.Vehicle == VehicleKind.Unknown)
		{
			await notifier.NotifyAsync(CarTexts.SharedParkedTitle, CarTexts.SharedParkedBody, cancellationToken).ConfigureAwait(false);
		}

		return ParkedDelivery.NotSaved;
	}

	/// <summary>
	/// Saves the car and decides about its place. This account decides before the save, so that the headline is stored with the car; the
	/// second person saves first, because the server decides about the car it holds, and stores no headline.
	/// </summary>
	/// <param name="car">The car, without a headline.</param>
	/// <param name="accuracy">The accuracy the decision is made with, in metres.</param>
	/// <param name="usesOwnCard">Whether the card of this account decides.</param>
	/// <param name="culture">The language of the headline.</param>
	/// <param name="cancellationToken">Cancels the work.</param>
	/// <returns>A task with the car as saved and the decision, or <see langword="null"/> when the car was not saved.</returns>
	private async Task<(ParkedCar Car, SpotDecision Decision)?> SaveAndDecideAsync(ParkedCar car, double accuracy, bool usesOwnCard, CultureInfo culture, CancellationToken cancellationToken)
	{
		if (!usesOwnCard && !await TrySaveAsync(car, cancellationToken).ConfigureAwait(false))
		{
			return null;
		}

		var decision = (await decider.DecideAsync(car, accuracy, cancellationToken).ConfigureAwait(false)).Decision;
		if (!usesOwnCard)
		{
			return (car, decision);
		}

		var decided = car with { Status = DecisionTextFormatter.Headline(decision, culture) };
		return await TrySaveAsync(decided, cancellationToken).ConfigureAwait(false) ? (decided, decision) : null;
	}

	/// <summary>
	/// Saves the car, and tells the driver when a change of sharing lost it.
	/// </summary>
	/// <param name="car">The car.</param>
	/// <param name="cancellationToken">Cancels the notification.</param>
	/// <returns>A task with <see langword="false"/> when the car was not saved.</returns>
	private async Task<bool> TrySaveAsync(ParkedCar car, CancellationToken cancellationToken)
	{
		if (await settings.SaveCarAsync(car).ConfigureAwait(false) != CarSaveOutcome.DroppedBySharing)
		{
			return true;
		}

		// Told once: the screen that is open may have said it already. What is told here is not said again at the next opening.
		var isUntold = shares.TakeDroppedChange();
		if (isUntold || !visibility.IsVisible)
		{
			await notifier.NotifyAsync(CarTexts.NotSavedTitle, CarTexts.NotSavedBody, cancellationToken).ConfigureAwait(false);
		}

		return false;
	}

	/// <summary>
	/// Builds the text of the alert: the explanation, then the tariff and the nearest free spot when parking is not free. The second
	/// person of a shared car gets the cautions instead of a free spot, which would be one for the wrong card.
	/// </summary>
	/// <param name="decision">The answer for the place.</param>
	/// <param name="place">Where the car stands.</param>
	/// <param name="usesOwnCard">Whether the card of this account decided.</param>
	/// <param name="culture">The language to write in.</param>
	/// <param name="cancellationToken">Cancels the search.</param>
	/// <returns>A task with the text.</returns>
	private async Task<string> BuildBodyAsync(SpotDecision decision, GeoPoint place, bool usesOwnCard, CultureInfo culture, CancellationToken cancellationToken)
	{
		var body = DecisionTextFormatter.Detail(decision, culture);
		if (!usesOwnCard)
		{
			var tariffLine = DecisionTextFormatter.Tariff(decision, culture);
			return string.Join(" · ", new[] { body, tariffLine }.Concat(DecisionTextFormatter.Notes(decision, culture)).Where(part => !string.IsNullOrEmpty(part)));
		}

		if (decision.Status == SpotStatus.Free)
		{
			return body;
		}

		if (DecisionTextFormatter.Tariff(decision, culture) is { Length: > 0 } tariff)
		{
			body += $" · {tariff}";
		}

		if (decision.Zone is not null && await FindNearestFreeSpotAsync(place, cancellationToken).ConfigureAwait(false) is { } spot)
		{
			body += $" · {DecisionTextFormatter.NearestFreeSpot(spot.Label, spot.Metres, culture)}";
		}

		return body;
	}

	/// <summary>
	/// Searches the nearest spot where the card works.
	/// </summary>
	/// <param name="place">Where the search starts.</param>
	/// <param name="cancellationToken">Cancels the search.</param>
	/// <returns>A task with the spot, or <see langword="null"/> when there is none or the search failed.</returns>
	private async Task<FreeSpot?> FindNearestFreeSpotAsync(GeoPoint place, CancellationToken cancellationToken)
	{
		var found = await sender.Send(new FindFreeSpotsQuery(place.Latitude, place.Longitude, NearestSpotCount), cancellationToken).ConfigureAwait(false);
		return found.IsSuccess && found.Value.Count > 0 ? found.Value[0] : null;
	}
	#endregion
}
