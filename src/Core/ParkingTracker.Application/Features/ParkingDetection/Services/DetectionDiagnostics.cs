using ParkingTracker.Application.Features.ParkingDetection.Commands.HandleDroveAway;
using ParkingTracker.Domain.Features.ParkingDetection.ValueObjects;
using ParkingTracker.Domain.Features.ParkingDetection.ValueObjects.Motion;

namespace ParkingTracker.Application.Features.ParkingDetection.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The memory of the detection diagnostics screen (ADR-0046): a bounded buffer of the last <see cref="Capacity"/>
///              <see cref="DetectionEvent"/>s that the owner switches on while testing detection in the field. It lives in memory
///              only: nothing is written to disk, sent to the server or logged, it records nothing while switched off, and it is
///              emptied when switched off or when the process ends. It holds no position (R9): the typed record methods accept codes
///              and a distance that is rounded to 10 metres, never a fix or a point. One instance serves the app, so every member is
///              safe to call from the location thread, the loop and the screen.
/// </summary>
public sealed class DetectionDiagnostics
{
	#region Constants
	/// <summary>
	/// The most events the buffer keeps; the oldest one is dropped when a new one arrives.
	/// </summary>
	public const int Capacity = 500;

	/// <summary>
	/// The step in metres to which a distance is rounded before it is kept.
	/// </summary>
	public const int DistanceStepMetres = 10;
	#endregion

	#region Fields
	/// <summary>
	/// Clock that gives the moment of each event.
	/// </summary>
	private readonly TimeProvider clock;

	/// <summary>
	/// Guards <see cref="events"/> and <see cref="isEnabled"/>.
	/// </summary>
	private readonly Lock gate = new();

	/// <summary>
	/// The events, oldest first, at most <see cref="Capacity"/>.
	/// </summary>
	private readonly Queue<DetectionEvent> events = new();

	/// <summary>
	/// Whether events are recorded.
	/// </summary>
	private bool isEnabled;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="DetectionDiagnostics"/> class, switched off.
	/// </summary>
	/// <param name="clock">Clock that gives the moment of each event.</param>
	/// <exception cref="ArgumentNullException"><paramref name="clock"/> is <see langword="null"/>.</exception>
	public DetectionDiagnostics(TimeProvider clock)
	{
		ArgumentNullException.ThrowIfNull(clock);
		this.clock = clock;
	}
	#endregion

	#region Events
	/// <summary>
	/// Occurs when the buffer or the switch changed, so that the screen renders again. It can come from any thread.
	/// </summary>
	public event EventHandler? Changed;
	#endregion

	#region Properties
	/// <summary>
	/// Gets a value indicating whether events are recorded.
	/// </summary>
	public bool IsEnabled
	{
		get
		{
			lock (gate)
			{
				return isEnabled;
			}
		}
	}
	#endregion

	#region Public Methods
	/// <summary>
	/// Rounds a distance to <see cref="DistanceStepMetres"/>, the only precision the buffer keeps.
	/// </summary>
	/// <param name="metres">The distance in metres.</param>
	/// <returns>The rounded distance in metres.</returns>
	public static int RoundMetres(double metres)
	{
		return (int)(Math.Round(metres / DistanceStepMetres, MidpointRounding.AwayFromZero) * DistanceStepMetres);
	}

	/// <summary>
	/// Switches the recording on or off; switching it off empties the buffer.
	/// </summary>
	/// <param name="enabled"><see langword="true"/> to record, <see langword="false"/> to stop and forget.</param>
	public void SetEnabled(bool enabled)
	{
		lock (gate)
		{
			isEnabled = enabled;
			if (!enabled)
			{
				events.Clear();
			}
		}

		Changed?.Invoke(this, EventArgs.Empty);
	}

	/// <summary>
	/// Empties the buffer and keeps the switch as it is.
	/// </summary>
	public void Clear()
	{
		lock (gate)
		{
			events.Clear();
		}

		Changed?.Invoke(this, EventArgs.Empty);
	}

	/// <summary>
	/// Copies the buffer.
	/// </summary>
	/// <returns>The events, oldest first.</returns>
	public IReadOnlyList<DetectionEvent> Snapshot()
	{
		lock (gate)
		{
			return [.. events];
		}
	}

	/// <summary>
	/// Records a change of the mobility state.
	/// </summary>
	/// <param name="from">The state before.</param>
	/// <param name="to">The state after.</param>
	public void RecordStateChange(MobilityState from, MobilityState to)
	{
		Add(DetectionEventKind.StateChanged, to.ToString(), from.ToString(), null);
	}

	/// <summary>
	/// Records an activity transition.
	/// </summary>
	/// <param name="transition">The transition; only its activity and direction are kept.</param>
	public void RecordTransition(MotionTransition transition)
	{
		ArgumentNullException.ThrowIfNull(transition);
		Add(DetectionEventKind.ActivityTransition, transition.Activity.ToString(), transition.Entered ? "Entered" : "Left", null);
	}

	/// <summary>
	/// Records a change of the tracking mode of the background service.
	/// </summary>
	/// <param name="mode">The mode now in effect.</param>
	public void RecordMode(ParkingTrackingMode mode)
	{
		Add(DetectionEventKind.ModeChanged, mode.ToString(), null, null);
	}

	/// <summary>
	/// Records that a trip was confirmed.
	/// </summary>
	public void RecordTripConfirmed()
	{
		Add(DetectionEventKind.TripConfirmed, nameof(DetectionEventKind.TripConfirmed), null, null);
	}

	/// <summary>
	/// Records how the vehicle of a trip was told from the saved car.
	/// </summary>
	/// <param name="kind">The kind that was decided.</param>
	/// <param name="distanceMetres">The distance in metres from the origin of the trip to the car; it is rounded here.</param>
	public void RecordVehicleKind(VehicleKind kind, double distanceMetres)
	{
		Add(DetectionEventKind.VehicleKindDecided, kind.ToString(), null, RoundMetres(distanceMetres));
	}

	/// <summary>
	/// Records that a parking was found and handed to the command.
	/// </summary>
	public void RecordParkingFound()
	{
		Add(DetectionEventKind.ParkingFound, nameof(DetectionEventKind.ParkingFound), null, null);
	}

	/// <summary>
	/// Records the stop at the end of a ride in a vehicle that is not the car, for which nothing was saved.
	/// </summary>
	public void RecordRideEnded()
	{
		Add(DetectionEventKind.RideEnded, nameof(DetectionEventKind.RideEnded), null, null);
	}

	/// <summary>
	/// Records that the question whether the user drove away was not asked.
	/// </summary>
	public void RecordDepartureSuppressed()
	{
		Add(DetectionEventKind.DepartureSuppressed, nameof(DetectionEventKind.DepartureSuppressed), null, null);
	}

	/// <summary>
	/// Records the answer to the question whether the user drove away.
	/// </summary>
	/// <param name="outcome">The outcome of the command.</param>
	public void RecordDepartureAnswered(DroveAwayOutcome outcome)
	{
		Add(DetectionEventKind.DepartureAnswered, outcome.ToString(), null, null);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Adds an event when the recording is on, dropping the oldest one when the buffer is full, and tells the screen.
	/// </summary>
	/// <param name="kind">What happened.</param>
	/// <param name="subject">The code of what it is about.</param>
	/// <param name="detail">A second code, or <see langword="null"/>.</param>
	/// <param name="metres">A rounded distance, or <see langword="null"/>.</param>
	private void Add(DetectionEventKind kind, string subject, string? detail, int? metres)
	{
		lock (gate)
		{
			if (!isEnabled)
			{
				return;
			}

			if (events.Count >= Capacity)
			{
				events.Dequeue();
			}

			events.Enqueue(new DetectionEvent(clock.GetUtcNow(), kind, subject, detail, metres));
		}

		Changed?.Invoke(this, EventArgs.Empty);
	}
	#endregion
}
