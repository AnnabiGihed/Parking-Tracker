using ParkingTracker.Application.Features.Availability.Abstractions;
using ParkingTracker.Application.Features.CarSharing.Abstractions;
using ParkingTracker.Application.Features.CarSharing.Services;
using ParkingTracker.Application.Features.ParkingDetection.Abstractions;
using ParkingTracker.Application.Features.ParkingDetection.Services;
using ParkingTracker.Application.Features.ParkingDetection.Services.MoveCar;
using ParkingTracker.Application.Features.Shared.Abstractions;
using ParkingTracker.Application.Resources;
using ParkingTracker.Domain.Features.ParkingDetection.Services;
using ParkingTracker.Domain.Features.ParkingDetection.ValueObjects;
using Pivot.Framework.Application.Abstractions.Messaging.Commands;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Application.Features.ParkingDetection.Commands.HandleDroveAway;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Handles <see cref="HandleDroveAwayCommand"/>: reads the saved car and, when <see cref="CarDeparture.HasLeft"/> says
///              the user drove away from it, cancels the alarms of the timer and leaves the car with its timer, the same step as
///              "I left" on the Car tab, and then removes the alerts before the paid hours (ADR-0056). The user hears about it once: the car is gone afterwards, so the rule cannot fire again.
///              With the app on screen no notification is sent and the outcome is <see cref="DroveAwayOutcome.OnScreen"/>. The departure is
///              also offered to the availability sender (ADR-0045) with the place of the car, read before the car is cleared and
///              offered once it is cleared, so that a failed clear cannot repeat the event; the sender never waits and never fails. When the car
///              was already gone, or a car parked later is saved, nothing is told and the answer is "still parked". While the car is shared
///              (ADR-0058), only the phone whose trip started at the car clears it, and it tells and reports the departure only when the
///              removal is confirmed. A side that was never read changes nothing.
/// </summary>
public sealed class HandleDroveAwayCommandHandler : ICommandHandler<HandleDroveAwayCommand, DroveAwayOutcome>
{
	#region Fields
	/// <summary>
	/// Says whose car it is.
	/// </summary>
	private readonly ICarDecider decider;

	/// <summary>
	/// The saved settings, which hold the car and the timer.
	/// </summary>
	private readonly ISettingsStore settings;

	/// <summary>
	/// Cancels the alarms of the timer.
	/// </summary>
	private readonly IAlarmScheduler alarms;

	/// <summary>
	/// Shows the alert.
	/// </summary>
	private readonly INotifier notifier;

	/// <summary>
	/// Tells whether the app is on screen, in which case no notification is sent.
	/// </summary>
	private readonly IAppVisibility visibility;

	/// <summary>
	/// Shares the departure when the driver switched sharing on.
	/// </summary>
	private readonly IAvailabilitySender availability;

	/// <summary>
	/// Removes the alerts before the paid hours.
	/// </summary>
	private readonly IMoveCarAlertPlanner planner;

	/// <summary>
	/// Plans the alarms of the timer of a car parked later.
	/// </summary>
	private readonly TimerRestorer timers;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="HandleDroveAwayCommandHandler"/> class.
	/// </summary>
	/// <param name="settings">The saved settings, which hold the car and the timer.</param>
	/// <param name="alarms">Cancels the alarms of the timer.</param>
	/// <param name="notifier">Shows the alert.</param>
	/// <param name="visibility">Tells whether the app is on screen, in which case no notification is sent.</param>
	/// <param name="availability">Shares the departure when the driver switched sharing on.</param>
	/// <param name="planner">Removes the alerts before the paid hours.</param>
	/// <param name="timers">Plans the alarms of a car parked later.</param>
	/// <param name="decider">Says whose car it is and decides about it.</param>
	public HandleDroveAwayCommandHandler(ISettingsStore settings, IAlarmScheduler alarms, INotifier notifier, IAppVisibility visibility, IAvailabilitySender availability, IMoveCarAlertPlanner planner, TimerRestorer timers, ICarDecider decider)
	{
		this.decider = decider;
		this.settings = settings;
		this.alarms = alarms;
		this.notifier = notifier;
		this.visibility = visibility;
		this.availability = availability;
		this.planner = planner;
		this.timers = timers;
	}
	#endregion

	#region Public Methods
	/// <inheritdoc />
	public async Task<Result<DroveAwayOutcome>> Handle(HandleDroveAwayCommand request, CancellationToken cancellationToken)
	{
		var car = await settings.GetCarAsync().ConfigureAwait(false);
		if (car is null || !CarDeparture.HasLeft(car, request.VehicleEnteredAt, request.VehicleExitedAt, request.LastGoodFix, request.LastVehicleFix))
		{
			return Result.Success(DroveAwayOutcome.StillParked);
		}

		// A shared car is cleared only by the phone whose trip started at it.
		var shared = await decider.ReadRoleAsync(cancellationToken).ConfigureAwait(false) is CarShareRole.Owner or CarShareRole.Member;
		if (shared && request.Vehicle != VehicleKind.Car)
		{
			return Result.Success(DroveAwayOutcome.StillParked);
		}

		// Asking for the side can show that the car read above was this account's own and that the shared one is another.
		if (shared && (await settings.GetCarAsync().ConfigureAwait(false))?.IsParkingOf(car.Time) != true)
		{
			return Result.Success(DroveAwayOutcome.StillParked);
		}

		// The car is cleared last: a failure before it leaves the car saved, so the next fix asks again and the user is still told.
		await alarms.CancelAsync(ReminderGroup.Timer, cancellationToken).ConfigureAwait(false);
		var outcome = await settings.LeaveCarAsync(car).ConfigureAwait(false);
		if (outcome is CarLeaveOutcome.AlreadyGone or CarLeaveOutcome.NewerCar)
		{
			// Another phone ended or replaced this parking: the alerts before the paid hours follow what is saved now.
			if (outcome == CarLeaveOutcome.NewerCar)
			{
				_ = await timers.RestoreAsync(cancellationToken).ConfigureAwait(false);
			}

			await planner.RefreshAsync(cancellationToken).ConfigureAwait(false);
			return Result.Success(DroveAwayOutcome.StillParked);
		}

		// After the clear, so that a refresh that runs in between finds no car and cannot plan the alerts again.
		await planner.CancelAsync(cancellationToken).ConfigureAwait(false);
		if (shared && outcome != CarLeaveOutcome.Removed)
		{
			return Result.Success(DroveAwayOutcome.Cleared);
		}

		// Offered only now: a clear that failed leaves the car saved, and the next fix would offer the same departure again.
		// A car that left a car park freed no space on the street (ADR-0055).
		if (!car.IsInCarPark)
		{
			_ = availability.ReportLeftAsync(car.Point, car.AccuracyMetres);
		}

		if (visibility.IsVisible)
		{
			return Result.Success(DroveAwayOutcome.OnScreen);
		}

		await notifier.NotifyDepartureAsync(CarTexts.DroveAwayTitle, CarTexts.DroveAwayBody, cancellationToken).ConfigureAwait(false);
		return Result.Success(DroveAwayOutcome.Notified);
	}
	#endregion
}
