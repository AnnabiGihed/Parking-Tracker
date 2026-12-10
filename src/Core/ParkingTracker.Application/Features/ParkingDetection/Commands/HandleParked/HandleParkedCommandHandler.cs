using System.Globalization;
using ParkingTracker.Application.Features.ParkingDetection.Abstractions;
using ParkingTracker.Application.Features.Shared.Abstractions;
using ParkingTracker.Application.Features.SpotDecisions.Queries.DecideSpot;
using ParkingTracker.Application.Features.SpotDecisions.Queries.FindFreeSpots;
using ParkingTracker.Application.Features.SpotDecisions.Texts;
using ParkingTracker.Domain.Features.Cars.ValueObjects;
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
///              spot, saves the car with the headline of the answer, and notifies the verdict first, in the words of the banner (<see cref="DecisionTextFormatter.AlertTitle"/>), with the explanation, the tariff
///              and, when parking is not free in a known zone, the nearest free spot. With the app on screen it sends no
///              notification and reports <see cref="ParkedDelivery.OnScreen"/>, so that the screen shows a message and checks the
///              place. A failed search for a free spot only leaves the suggestion out; a failed decision (broken reference data)
///              becomes the answer "can't verify", which is saved and notified like any other, because the user must be told.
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
	#endregion

	#region Fields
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
	public HandleParkedCommandHandler(ISender sender, ISettingsStore settings, INotifier notifier, IAppVisibility visibility, TimeProvider clock)
	{
		this.sender = sender;
		this.settings = settings;
		this.notifier = notifier;
		this.visibility = visibility;
		this.clock = clock;
	}
	#endregion

	#region Public Methods
	/// <inheritdoc />
	public async Task<Result<ParkedOutcome>> Handle(HandleParkedCommand request, CancellationToken cancellationToken)
	{
		var place = new GeoPoint(request.Latitude, request.Longitude);
		var accuracy = request.AccuracyMeters is > 0 ? Math.Min(request.AccuracyMeters.Value, SpotDecider.MaxGpsAccuracyMetres) : DefaultAccuracyMetres;
		var decision = await DecideAsync(place, accuracy, cancellationToken).ConfigureAwait(false);
		var culture = CultureInfo.CurrentUICulture;
		var headline = DecisionTextFormatter.Headline(decision, culture);
		await settings.SaveCarAsync(new ParkedCar(place, clock.GetLocalNow(), headline, string.Empty)).ConfigureAwait(false);
		if (visibility.IsVisible)
		{
			return Result.Success(new ParkedOutcome(headline, ParkedDelivery.OnScreen));
		}

		var body = await BuildBodyAsync(decision, place, culture, cancellationToken).ConfigureAwait(false);
		await notifier.NotifyAsync(DecisionTextFormatter.AlertTitle(decision, culture), body, cancellationToken).ConfigureAwait(false);
		return Result.Success(new ParkedOutcome(headline, ParkedDelivery.Notified));
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Decides the spot; a failed query (broken reference data) becomes the answer "can't verify" with the wording of the first
	/// version, so that the car is still saved and the user still hears about it.
	/// </summary>
	/// <param name="place">Where the car stands.</param>
	/// <param name="accuracy">The accuracy in metres.</param>
	/// <param name="cancellationToken">Cancels the decision.</param>
	/// <returns>A task with the answer.</returns>
	private async Task<SpotDecision> DecideAsync(GeoPoint place, double accuracy, CancellationToken cancellationToken)
	{
		var decided = await sender.Send(new DecideSpotQuery(place.Latitude, place.Longitude, accuracy), cancellationToken).ConfigureAwait(false);
		return decided.IsSuccess ? decided.Value : SpotDecision.CantVerify(DecisionReason.Of(ReasonCode.UnexpectedError));
	}

	/// <summary>
	/// Builds the text of the alert: the explanation, then the tariff and the nearest free spot when parking is not free.
	/// </summary>
	/// <param name="decision">The answer for the place.</param>
	/// <param name="place">Where the car stands.</param>
	/// <param name="culture">The language to write in.</param>
	/// <param name="cancellationToken">Cancels the search.</param>
	/// <returns>A task with the text.</returns>
	private async Task<string> BuildBodyAsync(SpotDecision decision, GeoPoint place, CultureInfo culture, CancellationToken cancellationToken)
	{
		var body = DecisionTextFormatter.Detail(decision, culture);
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
			body += string.Create(CultureInfo.InvariantCulture, $" · Nearest free spot for you: {spot.Label}, {Math.Round(spot.Metres, MidpointRounding.AwayFromZero)} m.");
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
