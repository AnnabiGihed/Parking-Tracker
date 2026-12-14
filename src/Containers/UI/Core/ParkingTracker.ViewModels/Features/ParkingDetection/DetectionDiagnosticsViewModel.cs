using System.Globalization;
using ParkingTracker.Application.Features.ParkingDetection.Commands.HandleDroveAway;
using ParkingTracker.Application.Features.ParkingDetection.Services;
using ParkingTracker.Domain.Features.ParkingDetection.ValueObjects;
using ParkingTracker.Domain.Features.ParkingDetection.ValueObjects.Motion;
using ParkingTracker.ViewModels.Features.Shared;
using ParkingTracker.ViewModels.Resources;

namespace ParkingTracker.ViewModels.Features.ParkingDetection;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The detection diagnostics view (T9, ADR-0046): the switch that starts and stops the recording, the mobility state now and
///              the recorded events, newest first, in words. It reads <see cref="DetectionDiagnostics"/>, which keeps codes in memory,
///              and turns each code into the text of the language of the screen, so the application layer never holds user text
///              (ADR-0044). It shows no position and sends nothing anywhere. It renders again when the buffer or the state changes
///              and stops listening when its scope ends.
/// </summary>
public sealed class DetectionDiagnosticsViewModel : ViewModelBase, IDisposable
{
	#region Constants
	/// <summary>
	/// The format of the time of day of a line.
	/// </summary>
	private const string TimeFormat = "HH:mm:ss";
	#endregion

	#region Fields
	/// <summary>
	/// The memory that holds the recorded events.
	/// </summary>
	private readonly DetectionDiagnostics diagnostics;

	/// <summary>
	/// The watcher that knows the mobility state.
	/// </summary>
	private readonly ParkingWatcher watcher;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="DetectionDiagnosticsViewModel"/> class and starts listening for changes.
	/// </summary>
	/// <param name="diagnostics">The memory that holds the recorded events.</param>
	/// <param name="watcher">The watcher that knows the mobility state.</param>
	/// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
	public DetectionDiagnosticsViewModel(DetectionDiagnostics diagnostics, ParkingWatcher watcher)
	{
		ArgumentNullException.ThrowIfNull(diagnostics);
		ArgumentNullException.ThrowIfNull(watcher);
		this.diagnostics = diagnostics;
		this.watcher = watcher;
		diagnostics.Changed += OnSourceChanged;
		watcher.StateChanged += OnStateChanged;
	}
	#endregion

	#region Properties
	/// <summary>
	/// Gets a value indicating whether events are recorded.
	/// </summary>
	public bool IsEnabled => diagnostics.IsEnabled;

	/// <summary>
	/// Gets the words for the mobility state now.
	/// </summary>
	public string StateText => TextOf(watcher.State);

	/// <summary>
	/// Gets the secondary line of the Account row: off, or on with the number of events kept.
	/// </summary>
	public string RowSubtitle => diagnostics.IsEnabled
		? ResourceText.Format(DetectionDiagnosticsTexts.RowOn, diagnostics.Snapshot().Count)
		: DetectionDiagnosticsTexts.RowOff;

	/// <summary>
	/// Gets the recorded events as lines, newest first.
	/// </summary>
	public IReadOnlyList<DiagnosticsLine> Lines => [.. diagnostics.Snapshot().Reverse().Select(ToLine)];
	#endregion

	#region Public Methods
	/// <summary>
	/// Gives the words for a mobility state.
	/// </summary>
	/// <param name="state">The state.</param>
	/// <returns>The state in the language of the screen.</returns>
	public static string TextOf(MobilityState state)
	{
		return state switch
		{
			MobilityState.Walking => DetectionDiagnosticsTexts.StateWalking,
			MobilityState.Starting => DetectionDiagnosticsTexts.StateStarting,
			MobilityState.Driving => DetectionDiagnosticsTexts.StateDriving,
			MobilityState.Riding => DetectionDiagnosticsTexts.StateRiding,
			MobilityState.Parked => DetectionDiagnosticsTexts.StateParked,
			_ => DetectionDiagnosticsTexts.StateUnknown,
		};
	}

	/// <summary>
	/// Gives the line for a recorded event.
	/// </summary>
	/// <param name="entry">The event.</param>
	/// <returns>The time of day and the words of the event, in the language of the screen.</returns>
	public static DiagnosticsLine ToLine(DetectionEvent entry)
	{
		ArgumentNullException.ThrowIfNull(entry);
		return new DiagnosticsLine(entry.Time.ToLocalTime().ToString(TimeFormat, CultureInfo.CurrentCulture), TextOf(entry));
	}

	/// <summary>
	/// Switches the recording on or off; switching it off empties the list.
	/// </summary>
	/// <param name="enabled"><see langword="true"/> to record.</param>
	public void SetEnabled(bool enabled) => diagnostics.SetEnabled(enabled);

	/// <summary>
	/// Empties the list and keeps the switch as it is.
	/// </summary>
	public void Clear() => diagnostics.Clear();
	#endregion

	#region IDisposable Implementation
	/// <inheritdoc />
	public void Dispose()
	{
		diagnostics.Changed -= OnSourceChanged;
		watcher.StateChanged -= OnStateChanged;
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Gives the words for an event.
	/// </summary>
	/// <param name="entry">The event.</param>
	/// <returns>The event in words; a code that no text is known for is shown as it is.</returns>
	private static string TextOf(DetectionEvent entry)
	{
		return entry.Kind switch
		{
			DetectionEventKind.StateChanged => ResourceText.Format(DetectionDiagnosticsTexts.EventStateChanged, StateName(entry.Subject), StateName(entry.Detail)),
			DetectionEventKind.ActivityTransition => ResourceText.Format(
				string.Equals(entry.Detail, nameof(MotionTransition.Entered), StringComparison.Ordinal) ? DetectionDiagnosticsTexts.EventActivityEntered : DetectionDiagnosticsTexts.EventActivityLeft,
				ActivityName(entry.Subject)),
			DetectionEventKind.ModeChanged => ResourceText.Format(DetectionDiagnosticsTexts.EventModeChanged, ModeName(entry.Subject)),
			DetectionEventKind.TripConfirmed => DetectionDiagnosticsTexts.EventTripConfirmed,
			DetectionEventKind.VehicleKindDecided => ResourceText.Format(
				string.Equals(entry.Subject, nameof(VehicleKind.Car), StringComparison.Ordinal) ? DetectionDiagnosticsTexts.EventVehicleCar : DetectionDiagnosticsTexts.EventVehicleOther,
				entry.Metres ?? 0),
			DetectionEventKind.ParkingFound => DetectionDiagnosticsTexts.EventParkingFound,
			DetectionEventKind.RideEnded => DetectionDiagnosticsTexts.EventRideEnded,
			DetectionEventKind.DepartureSuppressed => DetectionDiagnosticsTexts.EventDepartureSuppressed,
			DetectionEventKind.DepartureAnswered => ResourceText.Format(DetectionDiagnosticsTexts.EventDepartureAnswered, OutcomeName(entry.Subject)),
			_ => entry.Subject,
		};
	}

	/// <summary>
	/// Gives the words for the code of a mobility state.
	/// </summary>
	/// <param name="code">The name of the state, or <see langword="null"/>.</param>
	/// <returns>The state in words, or the code when it is not a state.</returns>
	private static string StateName(string? code)
	{
		return Enum.TryParse<MobilityState>(code, out var state) ? TextOf(state) : code ?? string.Empty;
	}

	/// <summary>
	/// Gives the words for the code of an activity.
	/// </summary>
	/// <param name="code">The name of the activity.</param>
	/// <returns>The activity in words, or the code when it is not an activity.</returns>
	private static string ActivityName(string code)
	{
		return Enum.TryParse<MotionActivity>(code, out var activity)
			? activity switch
			{
				MotionActivity.InVehicle => DetectionDiagnosticsTexts.ActivityInVehicle,
				MotionActivity.OnBicycle => DetectionDiagnosticsTexts.ActivityOnBicycle,
				MotionActivity.Walking => DetectionDiagnosticsTexts.ActivityWalking,
				MotionActivity.Running => DetectionDiagnosticsTexts.ActivityRunning,
				_ => DetectionDiagnosticsTexts.ActivityStill,
			}
			: code;
	}

	/// <summary>
	/// Gives the words for the code of a tracking mode.
	/// </summary>
	/// <param name="code">The name of the mode.</param>
	/// <returns>The mode in words, or the code when it is not a mode.</returns>
	private static string ModeName(string code)
	{
		if (!Enum.TryParse<ParkingTrackingMode>(code, out var mode))
		{
			return code;
		}

		return mode == ParkingTrackingMode.Active ? DetectionDiagnosticsTexts.ModeActive : DetectionDiagnosticsTexts.ModeIdle;
	}

	/// <summary>
	/// Gives the words for the code of the outcome of a departure check.
	/// </summary>
	/// <param name="code">The name of the outcome.</param>
	/// <returns>The outcome in words, or the code when it is not an outcome.</returns>
	private static string OutcomeName(string code)
	{
		return Enum.TryParse<DroveAwayOutcome>(code, out var outcome)
			? outcome switch
			{
				DroveAwayOutcome.Notified => DetectionDiagnosticsTexts.OutcomeNotified,
				DroveAwayOutcome.OnScreen => DetectionDiagnosticsTexts.OutcomeOnScreen,
				_ => DetectionDiagnosticsTexts.OutcomeStillParked,
			}
			: code;
	}

	/// <summary>
	/// Renders again when the buffer or the switch changed. It can be called from any thread.
	/// </summary>
	/// <param name="sender">The diagnostics memory.</param>
	/// <param name="e">Not used.</param>
	private void OnSourceChanged(object? sender, EventArgs e) => NotifyChanged();

	/// <summary>
	/// Renders again when the mobility state changed, which the state line shows also while the recording is off.
	/// </summary>
	/// <param name="sender">The watcher.</param>
	/// <param name="e">The change.</param>
	private void OnStateChanged(object? sender, MobilityStateChangedEventArgs e) => NotifyChanged();
	#endregion
}
