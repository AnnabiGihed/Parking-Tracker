using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Logging;
using ParkingTracker.App.Features.SpotDecisions;
using ParkingTracker.Application.Features.Accounts.Abstractions;
using ParkingTracker.Application.Features.ClientConfig.Abstractions;
using ParkingTracker.Application.Features.ParkingDetection.Abstractions;
using ParkingTracker.Application.Features.ParkingDetection.Services;
using ParkingTracker.Application.Features.Sectors.Abstractions;
using ParkingTracker.Application.Features.Shared.Abstractions;
using ParkingTracker.ViewModels.Features.Availability;
using ParkingTracker.ViewModels.Features.Car;
using ParkingTracker.ViewModels.Features.OccupiedSpaces;
using ParkingTracker.ViewModels.Features.Payment;
using ParkingTracker.ViewModels.Features.Shared;
using ParkingTracker.ViewModels.Features.SpotCheck;
using ParkingTracker.ViewModels.Features.SpotCheck.Tracking;

namespace ParkingTracker.App.Features.Shared;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : A component without markup that joins events of the phone to the view models. It is a component because the view
///              models live in the scope of the web view, which only components (and not the MAUI app) can reach. It answers a change
///              of the connection with <see cref="SpotCheckViewModel.HandleConnectivityChangeAsync"/>, a return to the app with
///              <see cref="LocationPermissionViewModel.RefreshAsync"/>, and a change between covered and not covered with a
///              vibration. It also keeps the background service of the parking alerts in line with the switch and the permissions
///              (when the app opens and when the user comes back), asks for the notification permission a few seconds after the
///              start while the alerts are on, and reads the saved car again on a return, because the service saves it while the
///              app is away. After a return and when the network is back, the alarms of the timer are planned again from the
///              saved timer, which another phone may have changed; without one they are left as they are. The start and a return also ask the server for the client configuration while signed in, and deliver the City
///              documents the answer asks for (ADR-0053). A parking found while the
///              app is on screen comes here instead of as a notification: it shows a message and checks the place. So does a departure
///              from the saved car: it shows a message and reads the saved car, which the handler cleared, again.
/// </summary>
public sealed partial class PlatformRelay : ComponentBase, IDisposable
{
	#region Static Instances
	/// <summary>
	/// How long after the start the notification permission is asked, so that it does not collide with the location question.
	/// </summary>
	private static readonly TimeSpan NotificationAskDelay = TimeSpan.FromSeconds(4);
	#endregion

	#region Injected Services
	/// <summary>
	/// Gets or sets the spot check, which answers a change of the connection and announces a change of coverage.
	/// </summary>
	[Inject]
	public SpotCheckViewModel Spot { get; set; } = null!;

	/// <summary>
	/// Gets or sets the location permission flow, which reads the permission again after the user came back.
	/// </summary>
	[Inject]
	public LocationPermissionViewModel Permission { get; set; } = null!;

	/// <summary>
	/// Gets or sets the layer of recently freed spots, which stops reading while the app is off screen.
	/// </summary>
	[Inject]
	public AvailabilityLayerViewModel AvailabilityLayer { get; set; } = null!;

	/// <summary>
	/// Gets or sets the layer of occupied parking spaces, which stops reading while the app is off screen.
	/// </summary>
	[Inject]
	public OccupiedSpacesLayerViewModel OccupiedSpacesLayer { get; set; } = null!;

	/// <summary>
	/// Gets or sets the connection status, which reports a change between online and offline.
	/// </summary>
	[Inject]
	public ConnectivityNetworkStatus Network { get; set; } = null!;

	/// <summary>
	/// Gets or sets the notifier of the "app resumed" moment.
	/// </summary>
	[Inject]
	public AppResumeNotifier Resume { get; set; } = null!;

	/// <summary>
	/// Gets or sets the vibrator.
	/// </summary>
	[Inject]
	public CoverageVibrator Vibrator { get; set; } = null!;

	/// <summary>
	/// Gets or sets the visibility of the app, whose changes stop and start the following of the position on the screen.
	/// </summary>
	[Inject]
	public AppVisibility Visibility { get; set; } = null!;

	/// <summary>
	/// Gets or sets the coordinator that starts and stops the background service of the parking alerts.
	/// </summary>
	[Inject]
	public IParkingAlertCoordinator Alerts { get; set; } = null!;

	/// <summary>
	/// Gets or sets the notifications of the phone, whose permission is asked while the alerts are on.
	/// </summary>
	[Inject]
	public INotifier Notifier { get; set; } = null!;

	/// <summary>
	/// Gets or sets the saved settings, which hold the alerts switch.
	/// </summary>
	[Inject]
	public ISettingsStore Settings { get; set; } = null!;

	/// <summary>
	/// Gets or sets the car dialog, whose saved car is read again after a return to the app.
	/// </summary>
	[Inject]
	public CarViewModel Car { get; set; } = null!;

	/// <summary>
	/// Gets or sets the offer of the parking timer, shown after a return from a payment application.
	/// </summary>
	[Inject]
	public TimerOfferViewModel TimerOffer { get; set; } = null!;

	/// <summary>
	/// Gets or sets the restorer of the timer alarms, run after the saved car was read again.
	/// </summary>
	[Inject]
	public TimerRestorer Timers { get; set; } = null!;

	/// <summary>
	/// Gets or sets the watcher of the background service, which reports a parking found while the app is on screen.
	/// </summary>
	[Inject]
	public ParkingWatcher Watcher { get; set; } = null!;

	/// <summary>
	/// Gets or sets the reaction of the screen to a parking found while the app is on screen.
	/// </summary>
	[Inject]
	public ParkedOnScreenResponder ParkedResponder { get; set; } = null!;

	/// <summary>
	/// Gets or sets the reaction of the screen to the user driving away from the saved car while the app is on screen.
	/// </summary>
	[Inject]
	public DroveAwayOnScreenResponder DroveAwayResponder { get; set; } = null!;

	/// <summary>
	/// Gets or sets the one-time question for the physical activity, asked once the alerts run and the app is on screen.
	/// </summary>
	[Inject]
	public ActivityPermissionPrompter ActivityPrompt { get; set; } = null!;

	/// <summary>
	/// Gets or sets the configuration the server gives the phone, which a return to the app asks for again while signed in.
	/// </summary>
	[Inject]
	public IClientConfigProvider Config { get; set; } = null!;

	/// <summary>
	/// Gets or sets the courier of the City documents the server asks this phone for.
	/// </summary>
	[Inject]
	public ICityDocumentsCourier Courier { get; set; } = null!;

	/// <summary>
	/// Gets or sets the account on the API, which says whether the phone holds a session.
	/// </summary>
	[Inject]
	public ISessionClient Session { get; set; } = null!;

	/// <summary>
	/// Gets or sets the clock that times the wait before the notification question.
	/// </summary>
	[Inject]
	public TimeProvider Clock { get; set; } = null!;

	/// <summary>
	/// Gets or sets the log, where a failure of one of these background reactions goes.
	/// </summary>
	[Inject]
	public ILogger<PlatformRelay> Logger { get; set; } = null!;
	#endregion

	#region Fields
	/// <summary>
	/// Lets one stop or start of the position following run at a time, so that a quick off and on cannot cross.
	/// </summary>
	private readonly SemaphoreSlim followGate = new(1, 1);
	#endregion

	#region Lifecycle Methods
	/// <inheritdoc />
	protected override void OnInitialized()
	{
		Network.OnlineChanged += OnOnlineChanged;
		Resume.Resumed += OnResumed;
		Spot.CoverageChanged += OnCoverageChanged;
		Watcher.ParkedOnScreen += OnParkedOnScreen;
		Watcher.DroveAwayOnScreen += OnDroveAwayOnScreen;
		Visibility.Changed += OnVisibilityChanged;
		_ = StartAlertsAsync();
		_ = RefreshConfigAsync();
	}
	#endregion

	#region IDisposable Implementation
	/// <inheritdoc />
	public void Dispose()
	{
		Network.OnlineChanged -= OnOnlineChanged;
		Resume.Resumed -= OnResumed;
		Spot.CoverageChanged -= OnCoverageChanged;
		Watcher.ParkedOnScreen -= OnParkedOnScreen;
		Watcher.DroveAwayOnScreen -= OnDroveAwayOnScreen;
		Visibility.Changed -= OnVisibilityChanged;
		followGate.Dispose();
	}
	#endregion

	#region Event Handlers
	/// <summary>
	/// Passes a change of the connection to the spot check and, when the network is back, to the parked car.
	/// </summary>
	/// <param name="sender">The connection status.</param>
	/// <param name="e">Whether the device is online now.</param>
	private async void OnOnlineChanged(object? sender, ValueEventArgs<bool> e)
	{
		try
		{
			await Spot.HandleConnectivityChangeAsync(e.Value).ConfigureAwait(false);
			if (e.Value)
			{
				// The pending write of the parked car goes to the server, and the headline and the notification are rebuilt (ADR-0043 section 5).
				await Car.HandleNetworkReturnedAsync().ConfigureAwait(false);
				await Timers.RestoreAsync().ConfigureAwait(false);
			}
		}
		catch (Exception exception)
		{
			LogConnectionChangeFailed(Logger, exception);
		}
	}

	/// <summary>
	/// Reads the location permission and the saved car again after the user came back to the app, and starts or stops the background
	/// service of the parking alerts to match, because the user may have allowed the location all the time in the settings. A return from a
	/// payment application offers the parking timer.
	/// </summary>
	/// <param name="sender">The notifier.</param>
	/// <param name="e">Nothing.</param>
	private async void OnResumed(object? sender, EventArgs e)
	{
		try
		{
			_ = RefreshConfigAsync();

			// Before the reads below: they can wait for the network, and the user may have opened another sheet by then.
			TimerOffer.HandleReturn();
			await Permission.RefreshAsync().ConfigureAwait(false);
			await Car.LoadAsync().ConfigureAwait(false);
			await Timers.RestoreAsync().ConfigureAwait(false);
			await ActivityPrompt.AskOnceAsync(await Alerts.ApplyAsync().ConfigureAwait(false)).ConfigureAwait(false);
		}
		catch (Exception exception)
		{
			LogResumeFailed(Logger, exception);
		}
	}

	/// <summary>
	/// Stops following the position when the app goes off screen and follows it again when it comes back, so that the GPS does not
	/// run in the pocket and no coverage change is announced there (ADR-0033). The layer of recently freed spots stops reading
	/// while the app is off screen and reads again when it is back.
	/// </summary>
	/// <param name="sender">The visibility of the app.</param>
	/// <param name="e">Whether the app is on screen now.</param>
	private async void OnVisibilityChanged(object? sender, ValueEventArgs<bool> e)
	{
		try
		{
			await followGate.WaitAsync().ConfigureAwait(false);
			try
			{
				// The state now, not the one of the event: a quick off and on ends with the app on screen.
				await (Visibility.IsVisible ? Spot.ResumeFromBackgroundAsync() : Spot.PauseForBackgroundAsync()).ConfigureAwait(false);
				if (Visibility.IsVisible)
				{
					await AvailabilityLayer.ResumeFromBackgroundAsync().ConfigureAwait(false);
					await OccupiedSpacesLayer.ResumeFromBackgroundAsync().ConfigureAwait(false);
				}
				else
				{
					AvailabilityLayer.PauseForBackground();
					OccupiedSpacesLayer.PauseForBackground();
				}
			}
			finally
			{
				followGate.Release();
			}
		}
		catch (Exception exception)
		{
			LogVisibilityChangeFailed(Logger, exception);
		}
	}

	/// <summary>
	/// Vibrates when the user's position became covered or not covered.
	/// </summary>
	/// <param name="sender">The spot check.</param>
	/// <param name="e">Whether the position is covered now.</param>
	private async void OnCoverageChanged(object? sender, ValueEventArgs<bool> e)
	{
		try
		{
			await Vibrator.VibrateAsync(e.Value ? CoverageVibration.CoveredPattern : CoverageVibration.NotCoveredPattern).ConfigureAwait(false);
		}
		catch (Exception exception)
		{
			LogVibrationFailed(Logger, exception);
		}
	}

	/// <summary>
	/// Shows the message for a parking found while the app is on screen, reads the saved car again and checks the place, as the
	/// first version did instead of sending a notification.
	/// </summary>
	/// <param name="sender">The watcher.</param>
	/// <param name="e">The headline, the place and the accuracy.</param>
	private async void OnParkedOnScreen(object? sender, ParkedOnScreenEventArgs e)
	{
		try
		{
			await ParkedResponder.RespondAsync(e).ConfigureAwait(false);
		}
		catch (Exception exception)
		{
			LogParkedOnScreenFailed(Logger, exception);
		}
	}

	/// <summary>
	/// Shows the message that the user drove away from the saved car and reads the saved car again, which the handler cleared.
	/// </summary>
	/// <param name="sender">The watcher.</param>
	/// <param name="e">Nothing.</param>
	private async void OnDroveAwayOnScreen(object? sender, EventArgs e)
	{
		try
		{
			await DroveAwayResponder.RespondAsync().ConfigureAwait(false);
		}
		catch (Exception exception)
		{
			LogDroveAwayOnScreenFailed(Logger, exception);
		}
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Asks the server for the configuration of the signed-in user at the start and after a return to the app, without holding the
	/// other reactions; the provider keeps what it has when the call fails. Then delivers the City documents the server asks for.
	/// </summary>
	/// <returns>A task that completes when the answer was applied or dropped.</returns>
	private async Task RefreshConfigAsync()
	{
		try
		{
			if (await Session.IsSignedInAsync().ConfigureAwait(false))
			{
				await Config.RefreshAsync().ConfigureAwait(false);
				await Courier.DeliverAsync(Config.Current.CityDocumentsWanted ?? []).ConfigureAwait(false);
			}
		}
		catch (Exception exception)
		{
			LogConfigRefreshFailed(Logger, exception);
		}
	}

	/// <summary>
	/// Asks for the notification permission a few seconds after the start (the location question comes first), while the alerts are
	/// on, as the first version did, then starts the background service when everything it needs is allowed.
	/// </summary>
	/// <returns>A task that completes when the service follows the switch.</returns>
	private async Task StartAlertsAsync()
	{
		try
		{
			await Task.Delay(NotificationAskDelay, Clock).ConfigureAwait(false);
			if (await Settings.GetAlertsEnabledAsync().ConfigureAwait(false))
			{
				await Notifier.RequestPermissionAsync().ConfigureAwait(false);
			}

			await ActivityPrompt.AskOnceAsync(await Alerts.ApplyAsync().ConfigureAwait(false)).ConfigureAwait(false);
		}
		catch (Exception exception)
		{
			LogAlertsStartFailed(Logger, exception);
		}
	}
	#endregion

	#region Logging
	/// <summary>
	/// Logs that showing the departure from the saved car while the app is on screen failed.
	/// </summary>
	/// <param name="logger">The log.</param>
	/// <param name="exception">What went wrong.</param>
	[LoggerMessage(Level = LogLevel.Error, Message = "Showing the departure from the car while the app is on screen failed")]
	private static partial void LogDroveAwayOnScreenFailed(ILogger logger, Exception exception);

	/// <summary>
	/// Logs that showing a parking found while the app was on screen failed.
	/// </summary>
	/// <param name="logger">The log.</param>
	/// <param name="exception">What went wrong.</param>
	[LoggerMessage(Level = LogLevel.Error, Message = "Showing a parking found while the app is on screen failed")]
	private static partial void LogParkedOnScreenFailed(ILogger logger, Exception exception);

	/// <summary>
	/// Logs that starting the parking alerts failed.
	/// </summary>
	/// <param name="logger">The log.</param>
	/// <param name="exception">What went wrong.</param>
	[LoggerMessage(Level = LogLevel.Error, Message = "Starting the parking alerts failed")]
	private static partial void LogAlertsStartFailed(ILogger logger, Exception exception);

	/// <summary>
	/// Logs that handling a change of the connection failed.
	/// </summary>
	/// <param name="logger">The log.</param>
	/// <param name="exception">What went wrong.</param>
	[LoggerMessage(Level = LogLevel.Error, Message = "Handling the change of the connection failed")]
	private static partial void LogConnectionChangeFailed(ILogger logger, Exception exception);

	/// <summary>
	/// Logs that reading the location permission after the resume failed.
	/// </summary>
	/// <param name="logger">The log.</param>
	/// <param name="exception">What went wrong.</param>
	[LoggerMessage(Level = LogLevel.Error, Message = "Reading the location permission after resume failed")]
	private static partial void LogResumeFailed(ILogger logger, Exception exception);

	/// <summary>
	/// Logs that refreshing the client configuration, or acting on it, failed.
	/// </summary>
	/// <param name="logger">The log.</param>
	/// <param name="exception">What went wrong.</param>
	[LoggerMessage(Level = LogLevel.Error, Message = "Refreshing the client configuration failed")]
	private static partial void LogConfigRefreshFailed(ILogger logger, Exception exception);

	/// <summary>
	/// Logs that stopping or starting the following of the position after a change of visibility failed.
	/// </summary>
	/// <param name="logger">The log.</param>
	/// <param name="exception">What went wrong.</param>
	[LoggerMessage(Level = LogLevel.Error, Message = "Stopping or starting the position after a change of visibility failed")]
	private static partial void LogVisibilityChangeFailed(ILogger logger, Exception exception);

	/// <summary>
	/// Logs that playing the vibration failed.
	/// </summary>
	/// <param name="logger">The log.</param>
	/// <param name="exception">What went wrong.</param>
	[LoggerMessage(Level = LogLevel.Error, Message = "Playing the vibration after a change of coverage failed")]
	private static partial void LogVibrationFailed(ILogger logger, Exception exception);
	#endregion
}
