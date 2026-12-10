using ParkingTracker.Application.Features.ParkingDetection.Services;
using ParkingTracker.Domain.Features.ParkingDetection.ValueObjects.Motion;

namespace ParkingTracker.ViewModels.Features.Shared.TestHooks;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : The parking detection part of what a test asks of the running app (<c>window.ptTest</c>): inject an activity
///              transition, which the emulator never produces, and read the mode of the background service and what the detector knows.
///              It goes through the same <see cref="ParkingWatcher"/> as the real receiver. The class is plain C#, so unit tests cover
///              it; the host exposes it only in a build made with <c>-p:EnableTestHooks=true</c>.
/// </summary>
public sealed class ParkingDetectionHooks
{
	#region Fields
	/// <summary>
	/// The watcher that receives the transitions and knows the detector.
	/// </summary>
	private readonly ParkingWatcher watcher;

	/// <summary>
	/// Clock that gives the moment of an injected transition.
	/// </summary>
	private readonly TimeProvider clock;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="ParkingDetectionHooks"/> class.
	/// </summary>
	/// <param name="watcher">The watcher that receives the transitions and knows the detector.</param>
	/// <param name="clock">Clock that gives the moment of an injected transition.</param>
	/// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
	public ParkingDetectionHooks(ParkingWatcher watcher, TimeProvider clock)
	{
		ArgumentNullException.ThrowIfNull(watcher);
		ArgumentNullException.ThrowIfNull(clock);
		this.watcher = watcher;
		this.clock = clock;
	}
	#endregion

	#region Public Methods
	/// <summary>
	/// Hands an activity transition that happened now to the watcher, as the receiver of Google Play services does.
	/// </summary>
	/// <param name="activity">The activity: <c>InVehicle</c>, <c>OnBicycle</c>, <c>Walking</c>, <c>Running</c> or <c>Still</c>.</param>
	/// <param name="entered"><see langword="true"/> when the activity started, <see langword="false"/> when it ended.</param>
	/// <returns>The state after the transition.</returns>
	/// <exception cref="ArgumentException">Thrown when the activity name is not known.</exception>
	public ParkingStateAnswer InjectTransition(string activity, bool entered)
	{
		if (!Enum.TryParse<MotionActivity>(activity, ignoreCase: true, out var parsed))
		{
			throw new ArgumentException($"Unknown activity \"{activity}\"", nameof(activity));
		}

		watcher.ObserveActivity(new MotionTransition(parsed, entered, clock.GetUtcNow()));
		return ParkingState();
	}

	/// <summary>
	/// Reads the mode of the background service and what the detector knows and waits for.
	/// </summary>
	/// <returns>The state.</returns>
	public ParkingStateAnswer ParkingState()
	{
		var snapshot = watcher.Describe();
		return new ParkingStateAnswer(
			watcher.AppliedMode.ToString(),
			snapshot.TripConfirmed,
			Math.Round(snapshot.DrivingSeconds, 1),
			Round(snapshot.DistanceFromAnchorMetres),
			Round(snapshot.StillAnchorAgeSeconds),
			Round(snapshot.LastFixAgeSeconds),
			snapshot.LastFixAccuracyMetres,
			Math.Round(snapshot.CooldownRemainingSeconds, 1),
			snapshot.InVehicle,
			snapshot.Waiting);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Rounds a value that may be missing to one decimal.
	/// </summary>
	/// <param name="value">The value.</param>
	/// <returns>The rounded value, or <see langword="null"/>.</returns>
	private static double? Round(double? value) => value is { } known ? Math.Round(known, 1) : null;
	#endregion
}
