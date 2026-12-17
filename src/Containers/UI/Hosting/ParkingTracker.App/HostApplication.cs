using Microsoft.Extensions.Logging;
using ParkingTracker.App.Features.Shared;
using ParkingTracker.ViewModels.Features.Shared.Settings;

namespace ParkingTracker.App;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : The MAUI application: opens the one window with the page that hosts the Blazor screens and tells the rest of the app
///              when the user comes back to it, so that the location permission is read again after a visit to the settings, and
///              whether the window is on screen, so that a parking alert is shown as a message instead of a notification. It also starts the
///              one-time deletion of the data that earlier releases kept on the phone (ADR-0043 section 6).
/// </summary>
public sealed partial class HostApplication : Microsoft.Maui.Controls.Application
{
	#region Fields
	/// <summary>
	/// Passes the "app resumed" moment on to the screens.
	/// </summary>
	private readonly AppResumeNotifier resumeNotifier;

	/// <summary>
	/// Records whether the window is on screen.
	/// </summary>
	private readonly AppVisibility visibility;

	/// <summary>
	/// Deletes the data that earlier releases kept on the phone.
	/// </summary>
	private readonly LeftoverDataCleanup cleanup;

	/// <summary>
	/// The log.
	/// </summary>
	private readonly ILogger<HostApplication> logger;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="HostApplication"/> class.
	/// </summary>
	/// <param name="resumeNotifier">Passes the "app resumed" moment on to the screens.</param>
	/// <param name="visibility">Records whether the window is on screen.</param>
	/// <param name="cleanup">Deletes the data that earlier releases kept on the phone.</param>
	/// <param name="logger">The log.</param>
	public HostApplication(AppResumeNotifier resumeNotifier, AppVisibility visibility, LeftoverDataCleanup cleanup, ILogger<HostApplication> logger)
	{
		this.resumeNotifier = resumeNotifier;
		this.visibility = visibility;
		this.cleanup = cleanup;
		this.logger = logger;
	}
	#endregion

	#region Logging
	/// <summary>
	/// Logs a failure of the background deletion of the leftover data.
	/// </summary>
	/// <param name="logger">The log.</param>
	/// <param name="exception">The failure.</param>
	[LoggerMessage(Level = LogLevel.Warning, Message = "The background deletion of the leftover data failed; it is tried again at the next start")]
	private static partial void LogCleanupFailed(ILogger logger, Exception exception);
	#endregion

	#region Overrides
	/// <inheritdoc />
	protected override Window CreateWindow(IActivationState? activationState)
	{
		// Starts on a pool thread; nothing waits for it, because no screen reads the data it deletes.
		_ = Task.Run(RunCleanupAsync);
		var window = new Window(new MainPage());
		window.Activated += (_, _) => visibility.MarkVisible();
		window.Deactivated += (_, _) => visibility.MarkHidden();
		window.Stopped += (_, _) => visibility.MarkHidden();
		window.Resumed += (_, _) => resumeNotifier.NotifyResumed();
		return window;
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Runs the deletion of the leftover data and observes its outcome, so that a failure never becomes an unobserved task exception or
	/// ends the app. The cleanup logs its own failures and tries again at the next start.
	/// </summary>
	/// <returns>A task that completes when the deletion ended.</returns>
	private async Task RunCleanupAsync()
	{
		try
		{
			_ = await cleanup.RunAsync().ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is not OutOfMemoryException)
		{
			// The next start tries again, and no screen reads the data it deletes, so the failure is only logged.
			LogCleanupFailed(logger, exception);
		}
	}
	#endregion
}
