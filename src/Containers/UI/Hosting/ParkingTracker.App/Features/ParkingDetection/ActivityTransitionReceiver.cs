using Android.App;
using Android.Content;
using Android.Gms.Location;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ParkingTracker.Application.Features.ParkingDetection.Services;
using ParkingTracker.Domain.Features.ParkingDetection.ValueObjects.Motion;

namespace ParkingTracker.App.Features.ParkingDetection;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : Receives the activity transitions that Google Play services deliver (ADR-0033): the user entered or left a vehicle, or
///              started walking, running, cycling or standing still. It converts each event, stamped with the elapsed-realtime clock,
///              to a <see cref="MotionTransition"/> and passes it to the <see cref="ParkingWatcher"/>. When no background service
///              exists in the process (the app was restarted), it asks <see cref="IParkingAlertCoordinator"/> to start it: an activity
///              transition is one of the system's exemptions for starting a foreground service from the background. It is not
///              exported and has no intent filter; only the <see cref="PendingIntent"/> that the session registers reaches it.
/// </summary>
/// <remarks>
/// This class depends on Android and Google Play services, so it cannot be unit-tested on a PC; the developer-PC check covers it
/// (docs/architecture.md, section 6.3). The conversion rules are in the watcher and the detector, which are tested.
/// </remarks>
[BroadcastReceiver(Name = "be.parkingtracker.app.ActivityTransitionReceiver", Enabled = true, Exported = false)]
public sealed partial class ActivityTransitionReceiver : BroadcastReceiver
{
	#region Overrides
	/// <inheritdoc />
	public override void OnReceive(Context? context, Intent? intent)
	{
		var services = IPlatformApplication.Current?.Services;
		if (services is null || intent is null || !ActivityTransitionResult.HasResult(intent))
		{
			return;
		}

		var transitions = ToTransitions(ActivityTransitionResult.ExtractResult(intent));
		if (transitions.Count == 0)
		{
			return;
		}

		// The work may start a service, so the system is asked to keep the process until it has finished.
		var pending = GoAsync();
		_ = HandleAsync(services, transitions, pending);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Converts the events of a result to transitions of the domain, leaving out activities the detection does not use.
	/// </summary>
	/// <param name="result">The result that Play services put in the intent, or <see langword="null"/>.</param>
	/// <returns>The transitions, in the order of the events.</returns>
	private static List<MotionTransition> ToTransitions(ActivityTransitionResult? result)
	{
		var transitions = new List<MotionTransition>();
		foreach (var item in result?.TransitionEvents ?? [])
		{
			if (ToActivity(item.ActivityType) is { } activity)
			{
				var entered = item.TransitionType == ActivityTransition.ActivityTransitionEnter;
				transitions.Add(new MotionTransition(activity, entered, ElapsedClock.ToUtc(item.ElapsedRealTimeNanos)));
			}
		}

		return transitions;
	}

	/// <summary>
	/// Maps the activity type of Play services to the activity of the domain.
	/// </summary>
	/// <param name="activityType">The <see cref="DetectedActivity"/> type.</param>
	/// <returns>The activity, or <see langword="null"/> for one the detection does not use.</returns>
	private static MotionActivity? ToActivity(int activityType)
	{
		return activityType switch
		{
			DetectedActivity.InVehicle => MotionActivity.InVehicle,
			DetectedActivity.OnBicycle => MotionActivity.OnBicycle,
			DetectedActivity.Walking => MotionActivity.Walking,
			DetectedActivity.Running => MotionActivity.Running,
			DetectedActivity.Still => MotionActivity.Still,
			_ => null,
		};
	}

	/// <summary>
	/// Passes the transitions to the watcher and starts the background service when none is running. A failure is logged; the
	/// broadcast is always finished.
	/// </summary>
	/// <param name="services">The root provider of the app.</param>
	/// <param name="transitions">The transitions.</param>
	/// <param name="pending">The handle that keeps the process alive; finished at the end.</param>
	/// <returns>A task that completes when the work ended.</returns>
	private static async Task HandleAsync(IServiceProvider services, List<MotionTransition> transitions, PendingResult? pending)
	{
		try
		{
			var watcher = services.GetRequiredService<ParkingWatcher>();
			foreach (var transition in transitions)
			{
				watcher.ObserveActivity(transition);
			}

			if (!services.GetRequiredService<ParkingServiceState>().IsRunning)
			{
				await services.GetRequiredService<IParkingAlertCoordinator>().ApplyAsync().ConfigureAwait(false);
			}
		}
		catch (Exception exception)
		{
			LogHandlingFailed(services.GetRequiredService<ILogger<ActivityTransitionReceiver>>(), exception);
		}
		finally
		{
			pending?.Finish();
		}
	}
	#endregion

	#region Logging
	/// <summary>
	/// Logs that handling the activity transitions failed.
	/// </summary>
	/// <param name="logger">The log.</param>
	/// <param name="exception">What went wrong.</param>
	[LoggerMessage(Level = LogLevel.Error, Message = "Handling the activity transitions failed")]
	private static partial void LogHandlingFailed(ILogger logger, Exception exception);
	#endregion
}
