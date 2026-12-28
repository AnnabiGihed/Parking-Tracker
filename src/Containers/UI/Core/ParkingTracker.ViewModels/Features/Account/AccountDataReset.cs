using Microsoft.Extensions.Logging;
using ParkingTracker.Application.Features.Cards.Services.Expiry;
using ParkingTracker.Application.Features.ParkingDetection.Abstractions;
using ParkingTracker.Application.Features.ParkingDetection.Services.MoveCar;
using ParkingTracker.ViewModels.Features.Car;
using ParkingTracker.ViewModels.Features.Card;
using ParkingTracker.ViewModels.Features.Places;
using ParkingTracker.ViewModels.Features.Shared.Settings;
using ParkingTracker.ViewModels.Features.Vehicles;

namespace ParkingTracker.ViewModels.Features.Account;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Makes the phone forget the data of an account and show the data of the one that is signed in (ADR-0043). The phone keeps
///              no data on disk, so there is nothing to delete: the stores forget what they hold in memory
///              (<see cref="AccountDataResetNotice"/>) and the view models read their data again through the loads they already have, which raise
///              their own <c>Changed</c> events, so that the chips, the favourites, the vehicle, the card line and the parked car show the
///              data of the account that is signed in. After a sign-out or a deletion the reminder alarms of the timer, the alerts before
///              the paid hours and the card expiry reminders are cancelled too, because they belong to the account that left.
/// </summary>
public sealed partial class AccountDataReset
{
	#region Fields
	/// <summary>
	/// Tells the stores to forget what they remembered.
	/// </summary>
	private readonly AccountDataResetNotice resetNotice;

	/// <summary>
	/// The saved places that the chips and the favourites show.
	/// </summary>
	private readonly PlacesViewModel places;

	/// <summary>
	/// The vehicle profile.
	/// </summary>
	private readonly VehicleViewModel vehicle;

	/// <summary>
	/// The residents' card and its line.
	/// </summary>
	private readonly CardViewModel card;

	/// <summary>
	/// The parked car and its timer.
	/// </summary>
	private readonly CarViewModel car;

	/// <summary>
	/// Cancels the reminders of the timer of the account that left.
	/// </summary>
	private readonly IAlarmScheduler alarms;

	/// <summary>
	/// The log.
	/// </summary>
	private readonly ILogger<AccountDataReset> logger;

	/// <summary>
	/// Removes the alerts before the paid hours of the account that left.
	/// </summary>
	private readonly IMoveCarAlertPlanner planner;

	/// <summary>
	/// Removes the card expiry reminders of the account that left.
	/// </summary>
	private readonly ICardExpiryReminderPlanner cardReminders;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="AccountDataReset"/> class.
	/// </summary>
	/// <param name="resetNotice">Tells the stores to forget what they remembered.</param>
	/// <param name="places">The saved places that the chips and the favourites show.</param>
	/// <param name="vehicle">The vehicle profile.</param>
	/// <param name="card">The residents' card and its line.</param>
	/// <param name="car">The parked car and its timer.</param>
	/// <param name="alarms">Cancels the reminders of the timer of the account that left.</param>
	/// <param name="logger">The log.</param>
	/// <param name="planner">Removes the alerts before the paid hours.</param>
	/// <param name="cardReminders">Removes the card expiry reminders.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public AccountDataReset(AccountDataResetNotice resetNotice, PlacesViewModel places, VehicleViewModel vehicle, CardViewModel card, CarViewModel car, IAlarmScheduler alarms, ILogger<AccountDataReset> logger, IMoveCarAlertPlanner planner, ICardExpiryReminderPlanner cardReminders)
	{
		ArgumentNullException.ThrowIfNull(resetNotice);
		ArgumentNullException.ThrowIfNull(places);
		ArgumentNullException.ThrowIfNull(vehicle);
		ArgumentNullException.ThrowIfNull(card);
		ArgumentNullException.ThrowIfNull(car);
		ArgumentNullException.ThrowIfNull(alarms);
		ArgumentNullException.ThrowIfNull(logger);
		ArgumentNullException.ThrowIfNull(planner);
		ArgumentNullException.ThrowIfNull(cardReminders);
		this.resetNotice = resetNotice;
		this.places = places;
		this.vehicle = vehicle;
		this.card = card;
		this.car = car;
		this.alarms = alarms;
		this.logger = logger;
		this.planner = planner;
		this.cardReminders = cardReminders;
	}
	#endregion

	#region Logging
	/// <summary>
	/// Logs a reminder alarm that could not be cancelled after the account left.
	/// </summary>
	/// <param name="logger">The log.</param>
	/// <param name="exception">What the scheduler reported.</param>
	[LoggerMessage(Level = LogLevel.Warning, Message = "The reminder alarms could not be cancelled after the account left")]
	private static partial void LogAlarmCancelFailed(ILogger logger, Exception exception);
	#endregion

	#region Public Methods
	/// <summary>
	/// Makes the stores forget their copies and the screens read the data of the signed-in account.
	/// </summary>
	/// <returns>A task that completes when the screens have read their data again.</returns>
	public async Task ReloadAsync()
	{
		resetNotice.Raise();
		await places.LoadAsync().ConfigureAwait(false);
		await vehicle.LoadAsync().ConfigureAwait(false);
		await card.RefreshLineAsync().ConfigureAwait(false);
		await car.LoadAsync().ConfigureAwait(false);
	}

	/// <summary>
	/// Forgets the data of the account that signed out or was deleted: cancels the reminder alarms of its timer, the alerts
	/// before the paid hours and the card expiry reminders, then reloads. A failure
	/// of the alarms is logged and does not stop the screens from reloading.
	/// </summary>
	/// <param name="cancellationToken">A token to cancel the alarm cancellation.</param>
	/// <returns>A task that completes when the alarms were cancelled (or the failure logged) and the screens have reloaded.</returns>
	public async Task ForgetAccountAsync(CancellationToken cancellationToken = default)
	{
		try
		{
			await alarms.CancelAsync(ReminderGroup.Timer, cancellationToken).ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is not OperationCanceledException)
		{
			LogAlarmCancelFailed(logger, exception);
		}

		// Through the planner, which also makes a refresh that is still waiting for its answer schedule nothing.
		await planner.CancelAsync(cancellationToken).ConfigureAwait(false);
		await cardReminders.CancelAsync(cancellationToken).ConfigureAwait(false);
		await ReloadAsync().ConfigureAwait(false);
	}
	#endregion
}
