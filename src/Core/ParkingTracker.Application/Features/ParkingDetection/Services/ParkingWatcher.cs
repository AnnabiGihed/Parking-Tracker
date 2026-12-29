using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ParkingTracker.Application.Features.ParkingDetection.Commands.HandleDroveAway;
using ParkingTracker.Application.Features.ParkingDetection.Commands.HandleParked;
using ParkingTracker.Application.Features.Shared.Abstractions;
using ParkingTracker.Domain.Features.Cars.ValueObjects;
using ParkingTracker.Domain.Features.ParkingDetection.Services;
using ParkingTracker.Domain.Features.ParkingDetection.ValueObjects;
using ParkingTracker.Domain.Features.ParkingDetection.ValueObjects.Motion;
using ParkingTracker.Domain.Features.Shared.Services.Geo;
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
///              It also derives the <see cref="MobilityState"/> after each fix, transition and look and raises
///              <see cref="StateChanged"/> when it changes (T9, ADR-0046). Each look reads the saved car and tells the vehicle of the
///              trip from it (<see cref="VehicleKindRule"/>), once per in-vehicle transition: for a vehicle that is not the car the
///              question whether the user drove away is not asked and a stop at the end of the ride saves nothing, so that boarding a
///              bus far from the car is not "You drove away". Events go to <see cref="DetectionDiagnostics"/>, and no log or event
///              carries a position.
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
	/// The saved settings, which hold the car that the vehicle of a trip is told from.
	/// </summary>
	private readonly ISettingsStore settings;

	/// <summary>
	/// The memory of the diagnostics screen.
	/// </summary>
	private readonly DetectionDiagnostics diagnostics;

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

	/// <summary>
	/// The mobility state that was last announced.
	/// </summary>
	private MobilityState state = MobilityState.Unknown;

	/// <summary>
	/// Whether a fix or a transition was seen since the last reset.
	/// </summary>
	private bool hasEvidence;

	/// <summary>
	/// Whether the last look found a car saved.
	/// </summary>
	private bool hasSavedCar;

	/// <summary>
	/// The kind of the vehicle that was decided for the in-vehicle transition of <see cref="vehicleKindFor"/>.
	/// </summary>
	private VehicleKind vehicleKind;

	/// <summary>
	/// The in-vehicle transition for which <see cref="vehicleKind"/> was decided, or <see langword="null"/> when none was.
	/// </summary>
	private DateTimeOffset? vehicleKindFor;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="ParkingWatcher"/> class.
	/// </summary>
	/// <param name="scopes">Creates the scope that the command is sent in.</param>
	/// <param name="clock">Clock that gives the moment of each look.</param>
	/// <param name="logger">The log, where a failed look goes.</param>
	/// <param name="settings">The saved settings, which hold the car that the vehicle of a trip is told from.</param>
	/// <param name="diagnostics">The memory of the diagnostics screen.</param>
	public ParkingWatcher(IServiceScopeFactory scopes, TimeProvider clock, ILogger<ParkingWatcher> logger, ISettingsStore settings, DetectionDiagnostics diagnostics)
	{
		ArgumentNullException.ThrowIfNull(scopes);
		ArgumentNullException.ThrowIfNull(clock);
		ArgumentNullException.ThrowIfNull(logger);
		ArgumentNullException.ThrowIfNull(settings);
		ArgumentNullException.ThrowIfNull(diagnostics);
		this.scopes = scopes;
		this.clock = clock;
		this.logger = logger;
		this.settings = settings;
		this.diagnostics = diagnostics;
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

	/// <summary>
	/// Occurs, on the thread that fed the detector or on one of the loop, when the mobility state changed.
	/// </summary>
	public event EventHandler<MobilityStateChangedEventArgs>? StateChanged;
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
	/// Gets the mobility state that was announced last.
	/// </summary>
	public MobilityState State
	{
		get
		{
			lock (gate)
			{
				return state;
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
		diagnostics.RecordMode(mode);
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
		MobilityStateChangedEventArgs? change;
		lock (gate)
		{
			var before = detector.IsTripConfirmed;
			detector.Observe(fix);
			confirmed = !before && detector.IsTripConfirmed;
			hasEvidence = true;
			change = EvaluateState(MobilityTrigger.Fix);
		}

		if (confirmed)
		{
			diagnostics.RecordTripConfirmed();
			LogTripConfirmed(logger, fix.AccuracyMetres);
		}

		Announce(change);
	}

	/// <summary>
	/// Passes a change of the physical activity to the detector and tells the listeners.
	/// </summary>
	/// <param name="transition">The change, with the moment it happened.</param>
	public void ObserveActivity(MotionTransition transition)
	{
		ArgumentNullException.ThrowIfNull(transition);
		MobilityStateChangedEventArgs? change;
		lock (gate)
		{
			detector.ObserveActivity(transition);
			hasEvidence = true;
			change = EvaluateState(MobilityTrigger.Transition);
		}

		diagnostics.RecordTransition(transition);
		Announce(change);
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
		MobilityStateChangedEventArgs? change;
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

			hasEvidence = false;
			vehicleKind = VehicleKind.Unknown;
			vehicleKindFor = null;
			change = EvaluateState(MobilityTrigger.Reset);
		}

		Announce(change);
	}

	/// <summary>
	/// Looks whether the user has parked and, when so, handles it once.
	/// </summary>
	/// <param name="cancellationToken">Cancels the handling.</param>
	/// <returns>A task with <see langword="true"/> when parking was found and handled.</returns>
	public async Task<bool> CheckAsync(CancellationToken cancellationToken = default)
	{
		await RefreshSavedCarAsync(cancellationToken).ConfigureAwait(false);
		await CheckDepartureSafelyAsync(cancellationToken).ConfigureAwait(false);
		GpsFix? parked;
		GpsFix? signalLoss;
		bool endsRide;
		VehicleKind vehicle;
		DateTimeOffset? enteredAt;
		MobilityStateChangedEventArgs? change = null;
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

			// Read before the acknowledgement, which forgets the trip.
			(signalLoss, vehicle, enteredAt) = ReadTrip(now);

			// Acknowledged before the handling, so that a slow answer cannot announce the same stop twice.
			endsRide = vehicle == VehicleKind.Other;
			detector.AcknowledgeParked(clock.GetUtcNow());
			vehicleKindFor = null;
			change = EvaluateState(MobilityTrigger.Look);
		}

		Announce(change);
		if (endsRide)
		{
			diagnostics.RecordRideEnded();
			LogRideEnded(logger);
			ParkingReported?.Invoke(this, EventArgs.Empty);
			return false;
		}

		RecordFound(parked);
		try
		{
			var handled = await HandleAsync(parked, signalLoss, vehicle, enteredAt, cancellationToken).ConfigureAwait(false);
			if (handled)
			{
				NoteCarSaved(true);
			}

			return handled;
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
	/// Reads the saved car, tells the vehicle of the trip from it and evaluates the state. A car that cannot be read counts as no car:
	/// the vehicle stays unknown and is treated as the car, which is the behaviour from before the vehicle was told apart.
	/// </summary>
	/// <param name="cancellationToken">Cancels the reading.</param>
	/// <returns>A task that completes when the state was evaluated.</returns>
	private async Task RefreshSavedCarAsync(CancellationToken cancellationToken)
	{
		var car = await ReadSavedCarAsync(cancellationToken).ConfigureAwait(false);
		MobilityStateChangedEventArgs? change;
		lock (gate)
		{
			hasSavedCar = car is not null;
			ClassifyVehicle(car);
			change = EvaluateState(MobilityTrigger.Look);
		}

		Announce(change);
	}

	/// <summary>
	/// Reads the saved car and logs a failure, so that a failed read never stops the look for a parking.
	/// </summary>
	/// <param name="cancellationToken">Cancels the reading.</param>
	/// <returns>The saved car, or <see langword="null"/> when none is saved or it could not be read.</returns>
	private async Task<ParkedCar?> ReadSavedCarAsync(CancellationToken cancellationToken)
	{
		try
		{
			return await settings.GetCarAsync().ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			throw;
		}
		catch (Exception exception)
		{
			LogCarReadFailed(logger, exception);
			return null;
		}
	}

	/// <summary>
	/// Tells the vehicle of the trip from the saved car, once per in-vehicle transition: a decided kind is kept, an undecided one is
	/// tried again because the origin of the trip may arrive later. Call it inside the lock.
	/// </summary>
	/// <param name="car">The saved car, or <see langword="null"/>.</param>
	private void ClassifyVehicle(ParkedCar? car)
	{
		if (detector.VehicleEnteredAt is not { } entered || (vehicleKindFor == entered && vehicleKind != VehicleKind.Unknown))
		{
			return;
		}

		var origin = detector.TripOrigin;
		var kind = VehicleKindRule.Classify(car, origin, entered);
		if (kind == VehicleKind.Unknown || car is null || origin is null)
		{
			return;
		}

		vehicleKind = kind;
		vehicleKindFor = entered;
		diagnostics.RecordVehicleKind(kind, GeoMath.Distance(origin.Point, car.Point));
	}

	/// <summary>
	/// Gives the kind of the vehicle of the current trip. Call it inside the lock.
	/// </summary>
	/// <returns>The decided kind, or <see cref="VehicleKind.Unknown"/> when none was decided for the current in-vehicle transition.</returns>
	private VehicleKind CurrentKind()
	{
		return vehicleKindFor is { } decidedFor && decidedFor == detector.VehicleEnteredAt ? vehicleKind : VehicleKind.Unknown;
	}

	/// <summary>
	/// Records that the saved car now exists or no longer does, which a handled parking or a handled departure changed, and
	/// announces the state that follows.
	/// </summary>
	/// <param name="isSaved"><see langword="true"/> when a car is saved now.</param>
	private void NoteCarSaved(bool isSaved)
	{
		MobilityStateChangedEventArgs? change;
		lock (gate)
		{
			hasSavedCar = isSaved;
			change = EvaluateState(MobilityTrigger.Look);
		}

		Announce(change);
	}

	/// <summary>
	/// Derives the state from what is known now and keeps it. Call it inside the lock, and <see cref="Announce"/> the result outside it.
	/// </summary>
	/// <param name="trigger">What made the watcher evaluate.</param>
	/// <returns>The change, or <see langword="null"/> when the state is the same.</returns>
	private MobilityStateChangedEventArgs? EvaluateState(MobilityTrigger trigger)
	{
		var facts = new MobilityFacts(hasEvidence, hasSavedCar, detector.IsTripConfirmed, detector.IsInVehicle, detector.HasTripAttempt, CurrentKind());
		var next = MobilityStateRule.Decide(facts);
		if (next == state)
		{
			return null;
		}

		var change = new MobilityStateChangedEventArgs(state, next, trigger);
		state = next;
		return change;
	}

	/// <summary>
	/// Records a state change in the diagnostics and the log and tells the listeners; the lock is not held, so a listener may call back.
	/// </summary>
	/// <param name="change">The change, or <see langword="null"/> when there is none.</param>
	private void Announce(MobilityStateChangedEventArgs? change)
	{
		if (change is null)
		{
			return;
		}

		diagnostics.RecordStateChange(change.From, change.To);
		LogStateChanged(logger, change.From, change.To, change.Trigger);
		StateChanged?.Invoke(this, change);
	}

	/// <summary>
	/// Records that a parking was found.
	/// </summary>
	/// <param name="parked">Where the car stands.</param>
	private void RecordFound(GpsFix parked)
	{
		diagnostics.RecordParkingFound();
		LogParkedFound(logger, parked.AccuracyMetres);
	}

	/// <summary>
	/// Reads what is known of the trip that ended. Called under the gate.
	/// </summary>
	/// <param name="now">The current moment.</param>
	/// <returns>Where the signal was lost, which vehicle it was, and when the driver got in.</returns>
	private (GpsFix? SignalLoss, VehicleKind Vehicle, DateTimeOffset? EnteredAt) ReadTrip(DateTimeOffset now) => (detector.FindSignalLoss(now), CurrentKind(), detector.VehicleEnteredAt);

	/// <summary>
	/// Sends the command for a stop that was found and tells the screen when the app is on it.
	/// </summary>
	/// <param name="parked">Where the car stands.</param>
	/// <param name="signalLoss">The last good fix before the signal was lost while driving, or <see langword="null"/>.</param>
	/// <param name="vehicle">Which vehicle the trip was in.</param>
	/// <param name="enteredAt">When the driver got in, or <see langword="null"/>.</param>
	/// <param name="cancellationToken">Cancels the handling.</param>
	/// <returns>A task with <see langword="true"/> when the stop was handled.</returns>
	private async Task<bool> HandleAsync(GpsFix parked, GpsFix? signalLoss, VehicleKind vehicle, DateTimeOffset? enteredAt, CancellationToken cancellationToken)
	{
		using var scope = scopes.CreateScope();
		var sender = scope.ServiceProvider.GetRequiredService<ISender>();
		var command = new HandleParkedCommand(parked.Point.Latitude, parked.Point.Longitude, parked.AccuracyMetres, signalLoss, vehicle, enteredAt);
		var result = await sender.Send(command, cancellationToken).ConfigureAwait(false);
		if (result.IsFailure)
		{
			LogHandlingFailed(logger, result.Error.Message);
			return false;
		}

		if (result.Value.Delivery == ParkedDelivery.OnScreen)
		{
			var saved = result.Value.CarPark?.Place ?? parked;
			ParkedOnScreen?.Invoke(this, new ParkedOnScreenEventArgs(result.Value.Headline, saved.Point, saved.AccuracyMetres, result.Value.CarPark));
		}

		return result.Value.Delivery != ParkedDelivery.NotSaved;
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

		diagnostics.RecordDepartureAnswered(result.Value);
		if (result.Value == DroveAwayOutcome.StillParked)
		{
			return;
		}

		lock (gate)
		{
			departureHandledFor = command.VehicleEnteredAt;
		}

		NoteCarSaved(false);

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

			// Boarding a bus away from the car is no departure of the car: the question is not put at all (ADR-0046).
			if (CurrentKind() == VehicleKind.Other)
			{
				departureHandledFor = entered;
				diagnostics.RecordDepartureSuppressed();
				return null;
			}

			departureAskedAt = good.Time;
			return new HandleDroveAwayCommand(entered, detector.VehicleExitedAt, good, detector.LastVehicleFix, CurrentKind());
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
	/// <param name="accuracy">The accuracy of the confirming fix in metres.</param>
	[LoggerMessage(Level = LogLevel.Information, Message = "Trip confirmed (accuracy {Accuracy} m)")]
	private static partial void LogTripConfirmed(ILogger logger, double accuracy);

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
	/// <param name="accuracy">The accuracy in metres.</param>
	[LoggerMessage(Level = LogLevel.Information, Message = "Parking found (accuracy {Accuracy} m)")]
	private static partial void LogParkedFound(ILogger logger, double accuracy);

	/// <summary>
	/// Logs that a stop at the end of a ride in a vehicle that is not the car saved nothing.
	/// </summary>
	/// <param name="logger">The log.</param>
	[LoggerMessage(Level = LogLevel.Information, Message = "Stop at the end of a ride in another vehicle: nothing saved")]
	private static partial void LogRideEnded(ILogger logger);

	/// <summary>
	/// Logs a change of the mobility state.
	/// </summary>
	/// <param name="logger">The log.</param>
	/// <param name="from">The state before.</param>
	/// <param name="to">The state after.</param>
	/// <param name="trigger">What made the watcher notice.</param>
	[LoggerMessage(Level = LogLevel.Information, Message = "Mobility state {From} to {To} ({Trigger})")]
	private static partial void LogStateChanged(ILogger logger, MobilityState from, MobilityState to, MobilityTrigger trigger);

	/// <summary>
	/// Logs that the saved car could not be read.
	/// </summary>
	/// <param name="logger">The log.</param>
	/// <param name="exception">What went wrong.</param>
	[LoggerMessage(Level = LogLevel.Warning, Message = "Reading the saved car failed; the vehicle is treated as the car")]
	private static partial void LogCarReadFailed(ILogger logger, Exception exception);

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
