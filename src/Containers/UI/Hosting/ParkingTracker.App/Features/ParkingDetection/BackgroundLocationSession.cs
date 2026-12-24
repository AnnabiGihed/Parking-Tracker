using Android.App;
using Android.Content;
using Android.Gms.Common.Apis;
using Android.Gms.Extensions;
using Android.Gms.Location;
using Android.OS;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.ApplicationModel;
using ParkingTracker.App.Features.SpotDecisions;
using ParkingTracker.Application.Features.CarParks.Abstractions;
using ParkingTracker.Application.Features.ParkingDetection.Abstractions;
using ParkingTracker.Application.Features.ParkingDetection.Services;
using ParkingTracker.Domain.Features.ParkingDetection.ValueObjects;
using ParkingTracker.Domain.Features.Shared.Services.Geo;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using AndroidLocation = Android.Locations.Location;

namespace ParkingTracker.App.Features.ParkingDetection;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : One run of the background service (ADR-0033). It follows the position only while a car trip is likely. In
///              <see cref="ParkingTrackingMode.Idle"/> it asks for no position when the activity transitions are registered (the
///              phone's activity recognition wakes it when the user enters a vehicle), or for a low-power position every minute
///              when they are not (the permission was refused or the registration failed), which wakes it when two fixes show
///              movement. In <see cref="ParkingTrackingMode.Active"/> it asks the fused provider for high-accuracy positions every
///              2 seconds with no minimum distance, so that a parked phone still proves it stands still, and runs the loop of the
///              <see cref="ParkingWatcher"/> that looks for a stop every 15 seconds. It hands positions and activity transitions to
///              the watcher and asks it, through <see cref="ParkingWatcher.DecideMode"/>, when to change mode; it holds no
///              detection rule. <see cref="Dispose"/> ends everything.
/// </summary>
/// <remarks>
/// This class depends on Android and Google Play services, so it cannot be unit-tested on a PC; the developer-PC check covers it
/// (docs/architecture.md, section 6.3). The rules it follows are in <see cref="ParkingModeRule"/> and the detector, which are tested.
/// </remarks>
internal sealed partial class BackgroundLocationSession : IDisposable
{
	#region Constants
	/// <summary>
	/// The accuracy given to a position that reports none, large enough that a decision treats it as unreliable.
	/// </summary>
	private const double UnknownAccuracyMetres = 9999;

	/// <summary>
	/// The time between positions asked of the device in <see cref="ParkingTrackingMode.Active"/>, in milliseconds.
	/// </summary>
	private const long ActiveIntervalMilliseconds = 2000;

	/// <summary>
	/// The time between low-power positions asked of the device in <see cref="ParkingTrackingMode.Idle"/> without activity
	/// recognition, in milliseconds.
	/// </summary>
	private const long IdleIntervalMilliseconds = 60_000;

	/// <summary>
	/// The least distance in metres between two low-power positions.
	/// </summary>
	private const float IdleMinimumDistanceMetres = 100;

	/// <summary>
	/// The request code of the <see cref="PendingIntent"/> of the activity transitions; one fixed code, so that a new registration
	/// replaces the old one.
	/// </summary>
	private const int TransitionRequestCode = 2851;

	/// <summary>
	/// How many times a failed change of mode is tried again.
	/// </summary>
	private const int MaxModeRetries = 3;
	#endregion

	#region Static Instances
	/// <summary>
	/// How long after a failed change of mode the next try comes; idle with activity transitions has no other tick.
	/// </summary>
	private static readonly TimeSpan ModeRetryDelay = TimeSpan.FromSeconds(30);

	/// <summary>
	/// The transitions that are registered: entering and leaving a vehicle, and entering the activities that tell a bicycle, a
	/// walker, a runner and a still phone. There is no single "on foot" transition.
	/// </summary>
	private static readonly (int Activity, int Transition)[] RegisteredTransitions =
	[
		(DetectedActivity.InVehicle, ActivityTransition.ActivityTransitionEnter),
		(DetectedActivity.InVehicle, ActivityTransition.ActivityTransitionExit),
		(DetectedActivity.OnBicycle, ActivityTransition.ActivityTransitionEnter),
		(DetectedActivity.Walking, ActivityTransition.ActivityTransitionEnter),
		(DetectedActivity.Running, ActivityTransition.ActivityTransitionEnter),
		(DetectedActivity.Still, ActivityTransition.ActivityTransitionEnter),
	];
	#endregion

	#region Fields
	/// <summary>
	/// The watcher that receives the fixes and the transitions and looks for a stop.
	/// </summary>
	private readonly ParkingWatcher watcher;

	/// <summary>
	/// The log, where the start, a mode change, a failure and the end go.
	/// </summary>
	private readonly ILogger<BackgroundLocationSession> logger;

	/// <summary>
	/// The car parks, which are read while the session lasts.
	/// </summary>
	private readonly ICarParkDirectory carParks;

	/// <summary>
	/// The context of the service, which the provider clients are made for.
	/// </summary>
	private readonly Context context;

	/// <summary>
	/// Tells whether the user allowed the physical activity.
	/// </summary>
	private readonly IActivityRecognitionPermissions permissions;

	/// <summary>
	/// Ends the whole run.
	/// </summary>
	private readonly CancellationTokenSource cancellation = new();

	/// <summary>
	/// Lets one mode change at a time run.
	/// </summary>
	private readonly SemaphoreSlim modeGate = new(1, 1);

	/// <summary>
	/// The callback registered with the provider; one callback for both modes, so that a new request replaces the old one.
	/// </summary>
	private readonly FusedLocationCallback callback;

	/// <summary>
	/// The mode that is in effect as a number, or -1 before the first one; read on the main looper and written from the thread pool,
	/// so only through <see cref="AppliedMode"/>.
	/// </summary>
	private int appliedModeValue = -1;

	/// <summary>
	/// Ends the loop of the watcher in <see cref="ParkingTrackingMode.Active"/>, or <see langword="null"/> when no loop runs.
	/// </summary>
	private CancellationTokenSource? loop;

	/// <summary>
	/// The intent that the activity transitions are delivered with, or <see langword="null"/> when none is registered.
	/// </summary>
	private PendingIntent? transitionIntent;

	/// <summary>
	/// Whether the activity transitions are registered; when not, <see cref="ParkingTrackingMode.Idle"/> uses low-power positions.
	/// </summary>
	private bool activityRegistered;

	/// <summary>
	/// When a low-power wake-up started the close following, in UTC ticks, or 0 when none did or the stop was reported; only through
	/// <see cref="ActiveSince"/>.
	/// </summary>
	private long activeSinceTicks;

	/// <summary>
	/// When the last change of mode failed, in <see cref="System.Environment.TickCount64"/> milliseconds; 0 when none failed since the last success.
	/// </summary>
	private long lastFailureAt;

	/// <summary>
	/// The low-power fixes of the last three minutes: at driving speed two neighbours are only about 100 m apart, so a fix is
	/// compared with all of them.
	/// </summary>
	private readonly List<GpsFix> lowPowerFixes = [];

	/// <summary>
	/// How many times the change of mode failed in a row, changed with <see cref="Interlocked"/>.
	/// </summary>
	private int retryAttempts;

	/// <summary>
	/// 0 or 1: whether <see cref="Dispose"/> ran already, changed with <see cref="Interlocked"/> so that it ends the run only once.
	/// </summary>
	private int disposed;
	#endregion

	#region Properties
	/// <summary>
	/// Gets or sets the mode that is in effect, or <see langword="null"/> before the first one.
	/// </summary>
	private ParkingTrackingMode? AppliedMode
	{
		get
		{
			var value = Volatile.Read(ref appliedModeValue);
			return value < 0 ? null : (ParkingTrackingMode)value;
		}

		set
		{
			Volatile.Write(ref appliedModeValue, value is { } mode ? (int)mode : -1);
		}
	}

	/// <summary>
	/// Gets or sets when a low-power wake-up started the close following, or <see langword="null"/> when none did.
	/// </summary>
	private DateTimeOffset? ActiveSince
	{
		get
		{
			var ticks = Volatile.Read(ref activeSinceTicks);
			return ticks == 0 ? null : new DateTimeOffset(ticks, TimeSpan.Zero);
		}

		set
		{
			Volatile.Write(ref activeSinceTicks, value is { } moment ? moment.UtcTicks : 0);
		}
	}
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="BackgroundLocationSession"/> class.
	/// </summary>
	/// <param name="watcher">The watcher that receives the fixes and the transitions and looks for a stop.</param>
	/// <param name="logger">The log, where the start, a mode change, a failure and the end go.</param>
	/// <param name="context">The context of the service.</param>
	/// <param name="permissions">Tells whether the user allowed the physical activity.</param>
	/// <param name="carParks">The car parks, which are read while the session lasts, whether or not the user drives.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public BackgroundLocationSession(ParkingWatcher watcher, ILogger<BackgroundLocationSession> logger, Context context, IActivityRecognitionPermissions permissions, ICarParkDirectory carParks)
	{
		ArgumentNullException.ThrowIfNull(watcher);
		ArgumentNullException.ThrowIfNull(logger);
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(permissions);
		ArgumentNullException.ThrowIfNull(carParks);
		this.watcher = watcher;
		this.logger = logger;
		this.context = context;
		this.permissions = permissions;
		this.carParks = carParks;

		// Availability changes need no action: the watcher looks at the clock, so a silent provider ends in "no stop found".
		callback = new FusedLocationCallback(OnLocation, _ => { });
	}
	#endregion

	#region Public Methods
	/// <summary>
	/// Registers the activity transitions when allowed and puts the session in the mode the detector asks for. Call it on the main
	/// thread, as the service does.
	/// </summary>
	/// <returns>A task that completes when the first mode is in effect.</returns>
	/// <exception cref="Java.Lang.SecurityException">Thrown when the location permission is missing.</exception>
	public async Task StartAsync()
	{
		try
		{
			activityRegistered = await RegisterTransitionsAsync().ConfigureAwait(false);
			watcher.ActivityObserved += OnActivityObserved;
			watcher.Looked += OnLooked;
			watcher.ParkingReported += OnParkingReported;
			await ApplyDecidedModeAsync().ConfigureAwait(false);
			carParks.StartReading();
			LogStarted(logger, activityRegistered);
		}
		catch
		{
			// The service never keeps a session that failed to start, so nobody else would end what it already registered.
			Dispose();
			throw;
		}
	}
	#endregion

	#region IDisposable Implementation
	/// <inheritdoc />
	/// <remarks>Calling it again does nothing: the system and the service may both end the run.</remarks>
	public void Dispose()
	{
		if (Interlocked.Exchange(ref disposed, 1) == 1)
		{
			return;
		}

		watcher.ActivityObserved -= OnActivityObserved;
		watcher.Looked -= OnLooked;
		watcher.ParkingReported -= OnParkingReported;
		carParks.StopReading();
		cancellation.Cancel();
		StopLoop();
		_ = ReleaseAsync();

		// A later run starts from nothing; the detector must not carry a trip over a service that was switched off.
		watcher.Reset();
		LogStopped(logger);
	}
	#endregion

	#region Event Handlers
	/// <summary>
	/// Passes a position of the device on to the watcher as a fix and, in the low-power mode, looks whether it wakes the session.
	/// </summary>
	/// <param name="location">The position.</param>
	private void OnLocation(AndroidLocation location)
	{
		var fix = ToFix(location);
		watcher.Observe(fix);
		if (AppliedMode == ParkingTrackingMode.Idle)
		{
			CheckWakeUp(fix);
		}

		_ = EvaluateModeAsync();
	}

	/// <summary>
	/// Looks whether a low-power fix, with the ones of the last three minutes, shows movement that wakes the session.
	/// </summary>
	/// <param name="fix">The new low-power fix.</param>
	private void CheckWakeUp(GpsFix fix)
	{
		lowPowerFixes.RemoveAll(old => fix.Time - old.Time > ParkingModeRule.WakeUpWindow);
		var woke = ParkingModeRule.IsWakeUpMovement(lowPowerFixes, fix);
		if (woke)
		{
			ActiveSince = DateTimeOffset.UtcNow;
		}

		if (logger.IsEnabled(LogLevel.Debug))
		{
			var moved = lowPowerFixes.Count == 0 ? 0 : lowPowerFixes.Max(old => GeoMath.Distance(old.Point, fix.Point));
#pragma warning disable CA1873 // Guarded by IsEnabled above.
			LogWakeUpDecision(logger, woke, lowPowerFixes.Count, Math.Round(moved), fix.AccuracyMetres);
#pragma warning restore CA1873
		}

		lowPowerFixes.Add(fix);
	}

	/// <summary>
	/// Gives the reason for a mode in words, for the log.
	/// </summary>
	/// <param name="mode">The mode.</param>
	/// <returns>The reason.</returns>
	private string ReasonFor(ParkingTrackingMode mode)
	{
		if (mode == ParkingTrackingMode.Idle)
		{
			return "no driving evidence in the last 10 minutes, or the stop was reported"; // not-user-text: reason for the log only, never shown to a user
		}

		if (watcher.IsInVehicle)
		{
			return "in a vehicle"; // not-user-text: reason for the log only, never shown to a user
		}

		return ActiveSince is not null ? "low-power wake-up" : "driving evidence in the last 10 minutes"; // not-user-text: reason for the log only, never shown to a user
	}

	/// <summary>
	/// Looks for a stop and for the mode at once after an activity transition: while the position is not followed no loop runs.
	/// </summary>
	/// <param name="sender">The watcher.</param>
	/// <param name="e">Nothing.</param>
	private void OnActivityObserved(object? sender, EventArgs e)
	{
		_ = LookAsync();
	}

	/// <summary>
	/// Decides the mode after each look of the loop.
	/// </summary>
	/// <param name="sender">The watcher.</param>
	/// <param name="e">Nothing.</param>
	private void OnLooked(object? sender, EventArgs e)
	{
		_ = EvaluateModeAsync();
	}

	/// <summary>
	/// Forgets the wake-up once a stop was reported, so that the session goes back to idle.
	/// </summary>
	/// <param name="sender">The watcher.</param>
	/// <param name="e">Nothing.</param>
	private void OnParkingReported(object? sender, EventArgs e)
	{
		ActiveSince = null;
		_ = EvaluateModeAsync();
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Converts a position of the device to a fix, stamped by the elapsed-realtime clock like the activity transitions.
	/// </summary>
	/// <param name="location">The position.</param>
	/// <returns>The fix.</returns>
	private static GpsFix ToFix(AndroidLocation location)
	{
		double? speed = location.HasSpeed ? location.Speed : null;
		var accuracy = location.HasAccuracy ? location.Accuracy : UnknownAccuracyMetres;
		return new GpsFix(new GeoPoint(location.Latitude, location.Longitude), accuracy, speed, ElapsedClock.ToUtc(location.ElapsedRealtimeNanos));
	}

	/// <summary>
	/// Builds the request of <see cref="ParkingTrackingMode.Active"/>: high accuracy, every 2 seconds, no minimum distance.
	/// </summary>
	/// <returns>The request.</returns>
	private static LocationRequest ActiveRequest()
	{
		return new LocationRequest.Builder(Priority.PriorityHighAccuracy, ActiveIntervalMilliseconds)
			.SetMinUpdateIntervalMillis(ActiveIntervalMilliseconds)
			.SetMinUpdateDistanceMeters(0)
			.Build();
	}

	/// <summary>
	/// Builds the request of <see cref="ParkingTrackingMode.Idle"/> without activity recognition: balanced power, every minute,
	/// 100 m apart.
	/// </summary>
	/// <returns>The request.</returns>
	private static LocationRequest LowPowerRequest()
	{
		return new LocationRequest.Builder(Priority.PriorityBalancedPowerAccuracy, IdleIntervalMilliseconds)
			.SetMinUpdateDistanceMeters(IdleMinimumDistanceMetres)
			.Build();
	}

	/// <summary>
	/// Looks for a stop and then for the mode; a failure is logged.
	/// </summary>
	/// <returns>A task that completes when both were done.</returns>
	private async Task LookAsync()
	{
		try
		{
			await watcher.CheckAsync(CancellationToken.None).ConfigureAwait(false);
		}
		catch (Exception exception)
		{
			LogLookFailed(logger, exception);
		}

		await EvaluateModeAsync().ConfigureAwait(false);
	}

	/// <summary>
	/// Asks the watcher for the mode and changes to it when it differs; a failure is logged.
	/// </summary>
	/// <returns>A task that completes when the mode is in effect.</returns>
	private async Task EvaluateModeAsync()
	{
		try
		{
			if (watcher.DecideMode(ActiveSince) == AppliedMode)
			{
				// Nothing to change: a failure of the past is forgotten.
				Volatile.Write(ref retryAttempts, 0);
				Volatile.Write(ref lastFailureAt, 0);
				return;
			}

			// After a failure the next try waits for the retry delay, however often fixes and looks ask.
			if (Volatile.Read(ref disposed) == 0 && !IsRetryHeldBack())
			{
				await ApplyDecidedModeAsync().ConfigureAwait(false);
				Volatile.Write(ref retryAttempts, 0);
				Volatile.Write(ref lastFailureAt, 0);
			}
		}
		catch (System.OperationCanceledException)
		{
			// The run ended.
		}
		catch (Exception exception)
		{
			Volatile.Write(ref lastFailureAt, System.Environment.TickCount64);
			LogModeFailed(logger, exception);
			ScheduleRetry();
		}
	}

	/// <summary>
	/// Tells whether the last change of mode failed less than <see cref="ModeRetryDelay"/> ago.
	/// </summary>
	/// <returns><see langword="true"/> when the next try must wait.</returns>
	private bool IsRetryHeldBack()
	{
		var failedAt = Volatile.Read(ref lastFailureAt);
		return failedAt != 0 && System.Environment.TickCount64 - failedAt < (long)ModeRetryDelay.TotalMilliseconds;
	}

	/// <summary>
	/// Tries a failed change of mode again after a while, a few times: nothing else would look at the mode in idle.
	/// </summary>
	private void ScheduleRetry()
	{
		if (Volatile.Read(ref disposed) == 1 || Interlocked.Increment(ref retryAttempts) > MaxModeRetries)
		{
			return;
		}

		_ = RetryLaterAsync();
	}

	/// <summary>
	/// Waits and looks at the mode again.
	/// </summary>
	/// <returns>A task that completes when the mode was looked at or the run ended.</returns>
	private async Task RetryLaterAsync()
	{
		try
		{
			await Task.Delay(ModeRetryDelay, cancellation.Token).ConfigureAwait(false);
		}
		catch (System.OperationCanceledException)
		{
			return;
		}

		await EvaluateModeAsync().ConfigureAwait(false);
	}

	/// <summary>
	/// Puts the session in the mode the watcher asks for, which is decided while holding the gate so that an older decision cannot
	/// win over a newer one: asks for the positions that mode needs and starts or ends the loop of the watcher.
	/// </summary>
	/// <returns>A task that completes when the mode is in effect.</returns>
	private async Task ApplyDecidedModeAsync()
	{
		await modeGate.WaitAsync(cancellation.Token).ConfigureAwait(false);
		try
		{
			var mode = watcher.DecideMode(ActiveSince);
			if (AppliedMode == mode || Volatile.Read(ref disposed) == 1)
			{
				return;
			}

			if (mode == ParkingTrackingMode.Active)
			{
				await RequestPositionsAsync(ActiveRequest()).ConfigureAwait(false);
				StartLoop();
				await SeedLastKnownPositionAsync().ConfigureAwait(false);
			}
			else
			{
				StopLoop();
				lowPowerFixes.Clear();
				await (activityRegistered ? RemovePositionsAsync() : RequestPositionsAsync(LowPowerRequest())).ConfigureAwait(false);
			}

			AppliedMode = mode;
			watcher.NoteAppliedMode(mode, ReasonFor(mode));
		}
		finally
		{
			modeGate.Release();
		}
	}

	/// <summary>
	/// Registers the callback with the provider for a request; the same callback replaces the request it had.
	/// </summary>
	/// <param name="request">The request.</param>
	/// <returns>A task that completes when the provider accepted the request.</returns>
	private Task RequestPositionsAsync(LocationRequest request)
	{
		return MainThread.InvokeOnMainThreadAsync(() => LocationServices.GetFusedLocationProviderClient(context).RequestLocationUpdatesAsync(request, callback, Looper.MainLooper!));
	}

	/// <summary>
	/// Removes the callback from the provider, so that no position is asked for.
	/// </summary>
	/// <returns>A task that completes when the provider no longer calls the callback.</returns>
	private Task RemovePositionsAsync()
	{
		return MainThread.InvokeOnMainThreadAsync(() => LocationServices.GetFusedLocationProviderClient(context).RemoveLocationUpdatesAsync(callback));
	}

	/// <summary>
	/// Hands the last known position to the watcher, which uses it only to tell where a trip began: a trip that an in-vehicle
	/// transition announces late starts from the last position before it. A failure is logged, because it is only a help.
	/// </summary>
	/// <returns>A task that completes when the position was handed over or the request failed.</returns>
	private async Task SeedLastKnownPositionAsync()
	{
		try
		{
			var last = await MainThread.InvokeOnMainThreadAsync(() => LocationServices.GetFusedLocationProviderClient(context).GetLastLocationAsync()).ConfigureAwait(false);
			if (last is AndroidLocation { HasAccuracy: true } location)
			{
				watcher.ObserveCached(ToFix(location));
			}
		}
		catch (Exception exception)
		{
			LogSeedFailed(logger, exception);
		}
	}

	/// <summary>
	/// Starts the loop of the watcher that looks for a stop every 15 seconds.
	/// </summary>
	private void StartLoop()
	{
		if (loop is not null)
		{
			return;
		}

		var source = CancellationTokenSource.CreateLinkedTokenSource(cancellation.Token);
		loop = source;

		// The loop ends by itself when the token is cancelled; it logs its own failures.
		_ = Task.Run(() => watcher.RunAsync(source.Token), source.Token);
	}

	/// <summary>
	/// Ends the loop of the watcher.
	/// </summary>
	private void StopLoop()
	{
		var source = Interlocked.Exchange(ref loop, null);
		source?.Cancel();
		source?.Dispose();
	}

	/// <summary>
	/// Registers the activity transitions with Google Play services.
	/// </summary>
	/// <returns>A task with <see langword="true"/> when they are registered; <see langword="false"/> when the permission is missing
	/// or the registration failed, which sends the session to the low-power fallback.</returns>
	private async Task<bool> RegisterTransitionsAsync()
	{
		if (!await permissions.IsGrantedAsync(cancellation.Token).ConfigureAwait(false))
		{
			return false;
		}

		try
		{
			var transitions = RegisteredTransitions
				.Select(item => new ActivityTransition.Builder().SetActivityType(item.Activity).SetActivityTransition(item.Transition).Build())
				.ToList();

			// Explicit, so that Android 14 accepts it; mutable, because Play services add the result to the intent.
			var intent = new Intent(context, typeof(ActivityTransitionReceiver));
			var flags = OperatingSystem.IsAndroidVersionAtLeast(31) ? PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Mutable : PendingIntentFlags.UpdateCurrent;
			var registered = PendingIntent.GetBroadcast(context, TransitionRequestCode, intent, flags)!;
			await ActivityRecognition.GetClient(context).RequestActivityTransitionUpdates(new ActivityTransitionRequest(transitions), registered).AsAsync().ConfigureAwait(false);
			transitionIntent = registered;
			return true;
		}
		catch (Exception exception) when (exception is Java.Lang.Exception or ApiException)
		{
			LogRegisterFailed(logger, exception);
			return false;
		}
	}

	/// <summary>
	/// Removes the position request and the activity transitions when the run ends; a failure is logged, because the service is
	/// ending anyway.
	/// </summary>
	/// <returns>A task that completes when both were removed.</returns>
	private async Task ReleaseAsync()
	{
		// Behind a mode change that is still running, so that the high-accuracy request it makes is removed again.
		await modeGate.WaitAsync(CancellationToken.None).ConfigureAwait(false);
		try
		{
			await RemovePositionsAsync().ConfigureAwait(false);
			if (transitionIntent is { } registered)
			{
				transitionIntent = null;
				await ActivityRecognition.GetClient(context).RemoveActivityTransitionUpdates(registered).AsAsync().ConfigureAwait(false);
			}
		}
		catch (Exception exception)
		{
			LogRemoveFailed(logger, exception);
		}
		finally
		{
			modeGate.Release();
			callback.Dispose();
			modeGate.Dispose();
			cancellation.Dispose();
		}
	}
	#endregion

	#region Logging
	/// <summary>
	/// Logs that the background run started.
	/// </summary>
	/// <param name="logger">The log.</param>
	/// <param name="activityRegistered">Whether the activity transitions are registered.</param>
	[LoggerMessage(Level = LogLevel.Information, Message = "Background run started for the parking alerts (activity transitions registered: {ActivityRegistered})")]
	private static partial void LogStarted(ILogger logger, bool activityRegistered);

	/// <summary>
	/// Logs that the background run stopped.
	/// </summary>
	/// <param name="logger">The log.</param>
	[LoggerMessage(Level = LogLevel.Information, Message = "Background run stopped")]
	private static partial void LogStopped(ILogger logger);

	/// <summary>
	/// Logs what a low-power fix told about waking the session.
	/// </summary>
	/// <param name="logger">The log.</param>
	/// <param name="woke">Whether it woke the session.</param>
	/// <param name="compared">How many earlier fixes of the last three minutes it was compared with.</param>
	/// <param name="farthest">The largest distance to one of them, in metres.</param>
	/// <param name="accuracy">The accuracy of the fix in metres.</param>
	[LoggerMessage(Level = LogLevel.Debug, Message = "Low-power fix: wake-up {Woke}, compared with {Compared} fixes, farthest {Farthest} m, accuracy {Accuracy} m")]
	private static partial void LogWakeUpDecision(ILogger logger, bool woke, int compared, double farthest, double accuracy);

	/// <summary>
	/// Logs that a change of mode failed.
	/// </summary>
	/// <param name="logger">The log.</param>
	/// <param name="exception">The cause.</param>
	[LoggerMessage(Level = LogLevel.Warning, Message = "Changing the mode of the background run failed")]
	private static partial void LogModeFailed(ILogger logger, Exception exception);

	/// <summary>
	/// Logs that registering the activity transitions failed, so that the run falls back to low-power positions.
	/// </summary>
	/// <param name="logger">The log.</param>
	/// <param name="exception">The cause.</param>
	[LoggerMessage(Level = LogLevel.Warning, Message = "The activity transitions could not be registered; low-power positions are used instead")]
	private static partial void LogRegisterFailed(ILogger logger, Exception exception);

	/// <summary>
	/// Logs that removing the updates from the providers failed.
	/// </summary>
	/// <param name="logger">The log.</param>
	/// <param name="exception">The cause.</param>
	[LoggerMessage(Level = LogLevel.Warning, Message = "Background location and activity updates could not be removed")]
	private static partial void LogRemoveFailed(ILogger logger, Exception exception);

	/// <summary>
	/// Logs that the look for a stop after an activity transition failed.
	/// </summary>
	/// <param name="logger">The log.</param>
	/// <param name="exception">The cause.</param>
	[LoggerMessage(Level = LogLevel.Error, Message = "Looking for a parking after an activity transition failed")]
	private static partial void LogLookFailed(ILogger logger, Exception exception);

	/// <summary>
	/// Logs that the last known position could not be read.
	/// </summary>
	/// <param name="logger">The log.</param>
	/// <param name="exception">The cause.</param>
	[LoggerMessage(Level = LogLevel.Information, Message = "The last known position could not be read")]
	private static partial void LogSeedFailed(ILogger logger, Exception exception);
	#endregion
}
