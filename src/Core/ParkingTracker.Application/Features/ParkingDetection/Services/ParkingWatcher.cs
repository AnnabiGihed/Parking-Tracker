using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ParkingTracker.Application.Features.ParkingDetection.Commands.HandleDroveAway;
using ParkingTracker.Application.Features.ParkingDetection.Commands.HandleParked;
using ParkingTracker.Domain.Features.ParkingDetection.Services;
using ParkingTracker.Domain.Features.ParkingDetection.ValueObjects;
using ParkingTracker.Domain.Features.ParkingDetection.ValueObjects.Motion;
using Pivot.Framework.Application.Abstractions.Messaging;

namespace ParkingTracker.Application.Features.ParkingDetection.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : Joins the pure <see cref="ParkingDetector"/> to the mediator for the background service: the service passes every
///              fix to <see cref="Observe"/> and every activity transition to <see cref="ObserveActivity"/>, and runs
///              <see cref="RunAsync"/>, which looks every 15 seconds whether the user has parked; when so it sends a
///              <see cref="HandleParkedCommand"/>, once per stop: the stop is acknowledged before the command is sent, and a
///              report holds the next one back for 10 minutes. A fix older than 30 seconds (a cached one) is dropped on arrival.
///              It also tells the service how closely to follow the position (<see cref="DecideMode"/>). The service lives outside the scope of the web view,
///              so the command is sent from a scope of its own, created from the root provider. When the app is on screen no
///              notification is sent; <see cref="ParkedOnScreen"/> tells the screen instead. Each look also asks, from a scope of its
///              own and outside the lock, whether the user drove away from the saved car (<see cref="HandleDroveAwayCommand"/>)
///              while the detector holds an in-vehicle transition and a fix after it; once the parked state ended for that
///              transition it is not asked again, and <see cref="DroveAwayOnScreen"/> tells the screen when the app is on it.
///              A failure of one look is logged and the next look goes on.
/// </summary>
public sealed partial class ParkingWatcher
{
	#region Static Instances
	/// <summary>
	/// The time between two looks at the detector.
	/// </summary>
	public static readonly TimeSpan CheckEvery = TimeSpan.FromSeconds(15);
	#endregion

	#region Fields
	/// <summary>
	/// Creates the scope that the command is sent in.
	/// </summary>
	private readonly IServiceScopeFactory scopes;

	/// <summary>
	/// Clock that gives the moment of each look.
	/// </summary>
	private readonly TimeProvider clock;

	/// <summary>
	/// The log, where a failed look goes.
	/// </summary>
	private readonly ILogger<ParkingWatcher> logger;

	/// <summary>
	/// Guards <see cref="detector"/>, which the location callback and the look touch from different threads.
	/// </summary>
	private readonly Lock gate = new();

	/// <summary>
	/// The detector, replaced by <see cref="Reset"/>.
	/// </summary>
	private ParkingDetector detector = new();

	/// <summary>
	/// The mode that the service reported last.
	/// </summary>
	private int appliedMode;

	/// <summary>
	/// The in-vehicle transition for which the parked state already ended, so that it is not asked about again.
	/// </summary>
	private DateTimeOffset? departureHandledFor;

	/// <summary>
	/// The time of the last good fix that was put to <see cref="HandleDroveAwayCommand"/>, so that the same fix is not asked twice.
	/// </summary>
	private DateTimeOffset? departureAskedAt;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="ParkingWatcher"/> class.
	/// </summary>
	/// <param name="scopes">Creates the scope that the command is sent in.</param>
	/// <param name="clock">Clock that gives the moment of each look.</param>
	/// <param name="logger">The log, where a failed look goes.</param>
	public ParkingWatcher(IServiceScopeFactory scopes, TimeProvider clock, ILogger<ParkingWatcher> logger)
	{
		ArgumentNullException.ThrowIfNull(scopes);
		ArgumentNullException.ThrowIfNull(clock);
		ArgumentNullException.ThrowIfNull(logger);
		this.scopes = scopes;
		this.clock = clock;
		this.logger = logger;
	}
	#endregion

	#region Events
	/// <summary>
	/// Occurs after an activity transition was recorded, so that the service looks for a parking and for the mode at once: while the
	/// position is not followed no loop runs.
	/// </summary>
	public event EventHandler? ActivityObserved;

	/// <summary>
	/// Occurs after each look of <see cref="RunAsync"/>, so that the service can decide whether to go on following the position.
	/// </summary>
	public event EventHandler? Looked;

	/// <summary>
	/// Occurs after a stop was handled, whether or not the handling worked, so that the service stops following the position.
	/// </summary>
	public event EventHandler? ParkingReported;

	/// <summary>
	/// Occurs, on a thread of the background loop, when a stop was found and handled while the app was on screen: the car is saved
	/// and the listener shows a message and checks the place, as the first version did instead of notifying.
	/// </summary>
	public event EventHandler<ParkedOnScreenEventArgs>? ParkedOnScreen;

	/// <summary>
	/// Occurs, on a thread of the background loop, when the user drove away from the saved car while the app was on screen: the
	/// parked state ended and the listener shows a message and reads the saved car again instead of a notification.
	/// </summary>
	public event EventHandler? DroveAwayOnScreen;
	#endregion

	#region Properties
	/// <summary>
	/// Gets a value indicating whether the detector saw an in-vehicle transition and no exit since.
	/// </summary>
	public bool IsInVehicle
	{
		get
		{
			lock (gate)
			{
				return detector.IsInVehicle;
			}
		}
	}

	/// <summary>
	/// Gets the mode the background service reported last.
	/// </summary>
	public ParkingTrackingMode AppliedMode => (ParkingTrackingMode)Volatile.Read(ref appliedMode);
	#endregion

	#region Public Methods
	/// <summary>
	/// Records the mode the background service is in, for the logs and the debug hooks, and logs the change with its reason.
	/// </summary>
	/// <param name="mode">The mode now in effect.</param>
	/// <param name="reason">Why the service changed to it.</param>
	public void NoteAppliedMode(ParkingTrackingMode mode, string reason)
	{
		ArgumentNullException.ThrowIfNull(reason);
		Volatile.Write(ref appliedMode, (int)mode);
		LogModeChanged(logger, mode, reason);
	}

	/// <summary>
	/// Describes what the detector knows and waits for.
	/// </summary>
	/// <returns>The snapshot at this moment.</returns>
	public ParkingDetectorSnapshot Describe()
	{
		lock (gate)
		{
			return detector.Describe(clock.GetUtcNow());
		}
	}

	/// <summary>
	/// Passes a fix of the device to the detector, unless it is older than <see cref="ParkingDetector.MaxFixAge"/>: the device hands
	/// out a cached fix when a request starts, and a cached fix says nothing about where the phone is now.
	/// </summary>
	/// <param name="fix">The fix.</param>
	public void Observe(GpsFix fix)
	{
		ArgumentNullException.ThrowIfNull(fix);
		if (clock.GetUtcNow() - fix.Time > ParkingDetector.MaxFixAge)
		{
			return;
		}

		ObserveCached(fix);
	}

	/// <summary>
	/// Passes a fix to the detector whatever its age: the last known position, which only tells where a trip began.
	/// </summary>
	/// <param name="fix">The fix.</param>
	public void ObserveCached(GpsFix fix)
	{
		ArgumentNullException.ThrowIfNull(fix);
		bool confirmed;
		lock (gate)
		{
			var before = detector.IsTripConfirmed;
			detector.Observe(fix);
			confirmed = !before && detector.IsTripConfirmed;
		}

		if (confirmed)
		{
			LogTripConfirmed(logger, fix.Point.Latitude, fix.Point.Longitude);
		}
	}

	/// <summary>
	/// Passes a change of the physical activity to the detector and tells the listeners.
	/// </summary>
	/// <param name="transition">The change, with the moment it happened.</param>
	public void ObserveActivity(MotionTransition transition)
	{
		ArgumentNullException.ThrowIfNull(transition);
		lock (gate)
		{
			detector.ObserveActivity(transition);
		}

		ActivityObserved?.Invoke(this, EventArgs.Empty);
	}

	/// <summary>
	/// Decides how closely the position is followed now.
	/// </summary>
	/// <param name="activeSince">When a low-power wake-up started the close following, or <see langword="null"/> when none did.</param>
	/// <returns>The mode the service should be in.</returns>
	public ParkingTrackingMode DecideMode(DateTimeOffset? activeSince)
	{
		lock (gate)
		{
			return ParkingModeRule.Decide(detector.IsInVehicle, detector.LastDrivingEvidence, activeSince, clock.GetUtcNow());
		}
	}

	/// <summary>
	/// Forgets everything seen so far, for example when the service starts again, except when the last report was made.
	/// </summary>
	public void Reset()
	{
		lock (gate)
		{
			// The cooldown survives a restart of the service, so that switching the alerts off and on does not repeat a report.
			var reported = detector.LastReport;
			detector = new ParkingDetector();
			departureHandledFor = null;
			departureAskedAt = null;
			if (reported is { } at)
			{
				detector.RestoreLastReport(at);
			}
		}
	}

	/// <summary>
	/// Looks whether the user has parked and, when so, handles it once.
	/// </summary>
	/// <param name="cancellationToken">Cancels the handling.</param>
	/// <returns>A task with <see langword="true"/> when parking was found and handled.</returns>
	public async Task<bool> CheckAsync(CancellationToken cancellationToken = default)
	{
		await CheckDepartureSafelyAsync(cancellationToken).ConfigureAwait(false);
		GpsFix? parked;
		lock (gate)
		{
			var now = clock.GetUtcNow();
			parked = detector.GetParkedFix(now);
			if (parked is null)
			{
				if (logger.IsEnabled(LogLevel.Debug))
				{
#pragma warning disable CA1873 // Guarded by IsEnabled above; the analyzer does not see through the generated method.
					LogLook(logger, detector.Describe(now).Waiting);
#pragma warning restore CA1873
				}

				return false;
			}

			// Acknowledged before the handling, so that a slow answer cannot announce the same stop twice.
			detector.AcknowledgeParked(clock.GetUtcNow());
		}

		LogParkedFound(logger, parked.Point.Latitude, parked.Point.Longitude, parked.AccuracyMetres);
		try
		{
			return await HandleAsync(parked, cancellationToken).ConfigureAwait(false);
		}
		finally
		{
			// After the handling: the service stops following the position now, which must not cut a command that is on its way.
			ParkingReported?.Invoke(this, EventArgs.Empty);
		}
	}

	/// <summary>
	/// Looks every <see cref="CheckEvery"/> until cancelled; an exception of one look is logged and does not end the loop.
	/// </summary>
	/// <param name="cancellationToken">Ends the loop.</param>
	/// <returns>A task that completes when cancelled.</returns>
	public async Task RunAsync(CancellationToken cancellationToken)
	{
		using var timer = new PeriodicTimer(CheckEvery, clock);
		try
		{
			while (await timer.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false))
			{
				// Not cancelled with the loop: the service ends the loop when the trip is over, and a stop that was found must still be handled.
				await CheckSafelyAsync(CancellationToken.None).ConfigureAwait(false);
				Looked?.Invoke(this, EventArgs.Empty);
			}
		}
		catch (OperationCanceledException)
		{
			// Cancelling is how the service ends the loop.
		}
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Sends the command for a stop that was found and tells the screen when the app is on it.
	/// </summary>
	/// <param name="parked">Where the car stands.</param>
	/// <param name="cancellationToken">Cancels the handling.</param>
	/// <returns>A task with <see langword="true"/> when the stop was handled.</returns>
	private async Task<bool> HandleAsync(GpsFix parked, CancellationToken cancellationToken)
	{
		using var scope = scopes.CreateScope();
		var sender = scope.ServiceProvider.GetRequiredService<ISender>();
		var command = new HandleParkedCommand(parked.Point.Latitude, parked.Point.Longitude, parked.AccuracyMetres);
		var result = await sender.Send(command, cancellationToken).ConfigureAwait(false);
		if (result.IsFailure)
		{
			LogHandlingFailed(logger, result.Error.Message);
			return false;
		}

		if (result.Value.Delivery == ParkedDelivery.OnScreen)
		{
			ParkedOnScreen?.Invoke(this, new ParkedOnScreenEventArgs(result.Value.Headline, parked.Point, command.AccuracyMeters));
		}

		return true;
	}

	/// <summary>
	/// Runs the departure question and logs what goes wrong, so that a failure there never holds back the look for a parking.
	/// </summary>
	/// <param name="cancellationToken">Cancels the handling.</param>
	/// <returns>A task that completes when the question was handled or its failure logged.</returns>
	private async Task CheckDepartureSafelyAsync(CancellationToken cancellationToken)
	{
		try
		{
			await CheckDepartureAsync(cancellationToken).ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			throw;
		}
		catch (Exception exception)
		{
			LogDepartureCheckFailed(logger, exception);
		}
	}

	/// <summary>
	/// Asks whether the user drove away from the saved car, when the detector holds an in-vehicle transition and a good fix that
	/// came after it and that fix was not put to the question yet, and tells the screen when the app is on it. The question is
	/// repeated with each new fix until the parked state ended, because the first fix after the transition is often still at the car.
	/// </summary>
	/// <param name="cancellationToken">Cancels the handling.</param>
	/// <returns>A task that completes when the answer was handled.</returns>
	private async Task CheckDepartureAsync(CancellationToken cancellationToken)
	{
		var command = TakeDepartureQuestion();
		if (command is null)
		{
			return;
		}

		using var scope = scopes.CreateScope();
		var sender = scope.ServiceProvider.GetRequiredService<ISender>();
		var result = await sender.Send(command, cancellationToken).ConfigureAwait(false);
		if (result.IsFailure)
		{
			LogDepartureFailed(logger, result.Error.Message);
			return;
		}

		if (result.Value == DroveAwayOutcome.StillParked)
		{
			return;
		}

		lock (gate)
		{
			departureHandledFor = command.VehicleEnteredAt;
		}

		if (result.Value == DroveAwayOutcome.OnScreen)
		{
			DroveAwayOnScreen?.Invoke(this, EventArgs.Empty);
		}
	}

	/// <summary>
	/// Builds the question whether the user drove away, from what the detector knows, and remembers the fix it puts to it.
	/// </summary>
	/// <returns>The command, or <see langword="null"/> when there is nothing new to ask.</returns>
	private HandleDroveAwayCommand? TakeDepartureQuestion()
	{
		lock (gate)
		{
			if (detector.VehicleEnteredAt is not { } entered
				|| entered == departureHandledFor
				|| detector.LastGoodFix is not { } good
				|| good.Time <= entered
				|| good.Time == departureAskedAt)
			{
				return null;
			}

			departureAskedAt = good.Time;
			return new HandleDroveAwayCommand(entered, detector.VehicleExitedAt, good, detector.LastVehicleFix);
		}
	}

	/// <summary>
	/// Runs one look and logs what goes wrong, so that the loop survives it.
	/// </summary>
	/// <param name="cancellationToken">Cancels the look.</param>
	/// <returns>A task that completes when the look ended.</returns>
	private async Task CheckSafelyAsync(CancellationToken cancellationToken)
	{
		try
		{
			await CheckAsync(cancellationToken).ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			throw;
		}
		catch (Exception exception)
		{
			LogCheckFailed(logger, exception);
		}
	}
	#endregion

	#region Logging
	/// <summary>
	/// Logs that a trip was confirmed.
	/// </summary>
	/// <param name="logger">The log.</param>
	/// <param name="latitude">Where the confirming fix was.</param>
	/// <param name="longitude">Where the confirming fix was.</param>
	[LoggerMessage(Level = LogLevel.Information, Message = "Trip confirmed at {Latitude}, {Longitude}")]
	private static partial void LogTripConfirmed(ILogger logger, double latitude, double longitude);

	/// <summary>
	/// Logs a change of mode of the background service.
	/// </summary>
	/// <param name="logger">The log.</param>
	/// <param name="mode">The new mode.</param>
	/// <param name="reason">Why.</param>
	[LoggerMessage(Level = LogLevel.Information, Message = "Mode is now {Mode}: {Reason}")]
	private static partial void LogModeChanged(ILogger logger, ParkingTrackingMode mode, string reason);

	/// <summary>
	/// Logs a look that found no parking, with what the detector waits for.
	/// </summary>
	/// <param name="logger">The log.</param>
	/// <param name="waiting">What the detector waits for.</param>
	[LoggerMessage(Level = LogLevel.Debug, Message = "No parking yet: {Waiting}")]
	private static partial void LogLook(ILogger logger, string waiting);

	/// <summary>
	/// Logs that a parking was found.
	/// </summary>
	/// <param name="logger">The log.</param>
	/// <param name="latitude">Where the car stands.</param>
	/// <param name="longitude">Where the car stands.</param>
	/// <param name="accuracy">The accuracy in metres.</param>
	[LoggerMessage(Level = LogLevel.Information, Message = "Parking found at {Latitude}, {Longitude} (accuracy {Accuracy} m)")]
	private static partial void LogParkedFound(ILogger logger, double latitude, double longitude, double accuracy);

	/// <summary>
	/// Logs that handling a stop failed.
	/// </summary>
	/// <param name="logger">The log.</param>
	/// <param name="message">Why it failed.</param>
	[LoggerMessage(Level = LogLevel.Warning, Message = "Handling the parking failed: {Message}")]
	private static partial void LogHandlingFailed(ILogger logger, string message);

	/// <summary>
	/// Logs that asking whether the user drove away failed.
	/// </summary>
	/// <param name="logger">The log.</param>
	/// <param name="message">Why it failed.</param>
	[LoggerMessage(Level = LogLevel.Warning, Message = "Handling the departure from the parking failed: {Message}")]
	private static partial void LogDepartureFailed(ILogger logger, string message);

	/// <summary>
	/// Logs that asking whether the user drove away threw.
	/// </summary>
	/// <param name="logger">The log.</param>
	/// <param name="exception">What went wrong.</param>
	[LoggerMessage(Level = LogLevel.Error, Message = "Asking whether the car was driven away failed")]
	private static partial void LogDepartureCheckFailed(ILogger logger, Exception exception);

	/// <summary>
	/// Logs that a look at the detector threw.
	/// </summary>
	/// <param name="logger">The log.</param>
	/// <param name="exception">What went wrong.</param>
	[LoggerMessage(Level = LogLevel.Error, Message = "Looking for a parking failed")]
	private static partial void LogCheckFailed(ILogger logger, Exception exception);
	#endregion
}
