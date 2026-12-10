using ParkingTracker.Domain.Features.ParkingDetection.ValueObjects;
using ParkingTracker.Domain.Features.ParkingDetection.ValueObjects.Motion;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;

namespace ParkingTracker.Domain.Tests.Features.ParkingDetection.TestDoubles;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : Builds, stretch by stretch, what the background service hands the detector on a real outing: a fix every 2 seconds
///              along a straight street while the phone is followed closely (also while it stands still, as the request has no
///              minimum distance), and the activity transitions, which arrive late. The stretches read like the story of the
///              outing: <c>Drive(120, 30).Stand(400)</c>.
/// </summary>
public sealed class FixSequence
{
	#region Constants
	/// <summary>
	/// Degrees of latitude per metre, on the sphere that <c>GeoMath</c> uses.
	/// </summary>
	private const double DegreesPerMetre = 1 / 111_195.0;

	/// <summary>
	/// The seconds between two fixes while the phone is followed closely.
	/// </summary>
	private const int FixEverySeconds = 2;
	#endregion

	#region Fields
	/// <summary>
	/// What happened so far, in the order it arrived.
	/// </summary>
	private readonly List<TrackEvent> events = [];

	/// <summary>
	/// The metres travelled north of the origin.
	/// </summary>
	private double travelledMetres;

	/// <summary>
	/// The accuracy radius given to the next fixes.
	/// </summary>
	private double accuracyMetres = 8;

	/// <summary>
	/// Whether the next fixes carry the speed of the device; otherwise it is missing, as on some phones.
	/// </summary>
	private bool reportsSpeed = true;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="FixSequence"/> class.
	/// </summary>
	/// <param name="start">The moment the sequence starts.</param>
	/// <param name="origin">The place the sequence starts from.</param>
	public FixSequence(DateTimeOffset start, GeoPoint origin)
	{
		Now = start;
		Origin = origin;
	}
	#endregion

	#region Properties
	/// <summary>
	/// Gets the place the sequence starts from.
	/// </summary>
	public GeoPoint Origin { get; }

	/// <summary>
	/// Gets the moment the sequence has reached.
	/// </summary>
	public DateTimeOffset Now { get; private set; }

	/// <summary>
	/// Gets the place the sequence has reached.
	/// </summary>
	public GeoPoint Position => new(Origin.Latitude + (travelledMetres * DegreesPerMetre), Origin.Longitude);

	/// <summary>
	/// Gets what happened so far, in the order it arrived.
	/// </summary>
	public IReadOnlyList<TrackEvent> Events => events;
	#endregion

	#region Public Methods
	/// <summary>
	/// Gives the next fixes this accuracy.
	/// </summary>
	/// <param name="metres">The accuracy radius in metres.</param>
	/// <returns>This sequence, to chain the next stretch.</returns>
	public FixSequence WithAccuracy(double metres)
	{
		accuracyMetres = metres;
		return this;
	}

	/// <summary>
	/// Makes the next fixes carry no speed, as on a phone that reports none.
	/// </summary>
	/// <returns>This sequence, to chain the next stretch.</returns>
	public FixSequence WithoutDeviceSpeed()
	{
		reportsSpeed = false;
		return this;
	}

	/// <summary>
	/// Moves north at a constant speed.
	/// </summary>
	/// <param name="seconds">How long the phone moves.</param>
	/// <param name="metresPerSecond">The speed.</param>
	/// <returns>This sequence, to chain the next stretch.</returns>
	public FixSequence Move(int seconds, double metresPerSecond)
	{
		for (var elapsed = 0; elapsed < seconds; elapsed += FixEverySeconds)
		{
			travelledMetres += metresPerSecond * FixEverySeconds;
			Now = Now.AddSeconds(FixEverySeconds);
			events.Add(new TrackEvent(Now, new GpsFix(Position, accuracyMetres, reportsSpeed ? metresPerSecond : null, Now), null));
		}

		return this;
	}

	/// <summary>
	/// Drives north at a constant speed.
	/// </summary>
	/// <param name="seconds">How long the car drives.</param>
	/// <param name="kilometresPerHour">The speed.</param>
	/// <returns>This sequence, to chain the next stretch.</returns>
	public FixSequence Drive(int seconds, double kilometresPerHour) => Move(seconds, kilometresPerHour / 3.6);

	/// <summary>
	/// Walks north at a constant speed.
	/// </summary>
	/// <param name="seconds">How long the user walks.</param>
	/// <param name="metresPerSecond">The speed; a calm walk is 1.4.</param>
	/// <returns>This sequence, to chain the next stretch.</returns>
	public FixSequence Walk(int seconds, double metresPerSecond) => Move(seconds, metresPerSecond);

	/// <summary>
	/// Stands still: the fixes keep coming from the same place.
	/// </summary>
	/// <param name="seconds">How long the phone stands still.</param>
	/// <returns>This sequence, to chain the next stretch.</returns>
	public FixSequence Stand(int seconds) => Move(seconds, 0);

	/// <summary>
	/// Sits still while the reported position jumps between two places, as indoors: a fix a few metres to the north, the next one at
	/// the place, and so on.
	/// </summary>
	/// <param name="seconds">How long the phone sits.</param>
	/// <param name="jumpMetres">How far each jump is.</param>
	/// <param name="claimedSpeed">The speed the device claims, or <see langword="null"/> for none.</param>
	/// <returns>This sequence, to chain the next stretch.</returns>
	public FixSequence Jitter(int seconds, double jumpMetres, double? claimedSpeed = null)
	{
		var jumped = false;
		for (var elapsed = 0; elapsed < seconds; elapsed += FixEverySeconds)
		{
			jumped = !jumped;
			var offset = jumped ? jumpMetres * DegreesPerMetre : 0;
			var point = new GeoPoint(Position.Latitude + offset, Position.Longitude);
			Now = Now.AddSeconds(FixEverySeconds);
			events.Add(new TrackEvent(Now, new GpsFix(point, accuracyMetres, claimedSpeed, Now), null));
		}

		return this;
	}

	/// <summary>
	/// Stands still while every fix lands at a random place within a few metres of the real one, in both directions, as the receiver
	/// of a parked phone does. The device reports speed 0 unless <see cref="WithoutDeviceSpeed"/> was called.
	/// </summary>
	/// <param name="seconds">How long the phone stands.</param>
	/// <param name="radiusMetres">The largest error of a fix in each direction.</param>
	/// <param name="spikeSpeed">A speed that about one fix in thirty reports instead of 0, as the fused provider does for a scattering
	/// fix, or <see langword="null"/> for none.</param>
	/// <returns>This sequence, to chain the next stretch.</returns>
	public FixSequence Scatter(int seconds, double radiusMetres, double? spikeSpeed = null)
	{
		var random = new Random(11);
		for (var elapsed = 0; elapsed < seconds; elapsed += FixEverySeconds)
		{
			var north = (random.NextDouble() * 2 - 1) * radiusMetres * DegreesPerMetre;
			var east = (random.NextDouble() * 2 - 1) * radiusMetres * DegreesPerMetre / Math.Cos(Position.Latitude * Math.PI / 180);
			var speed = spikeSpeed is { } spike && random.NextDouble() < 0.03 ? spike : 0;
			Now = Now.AddSeconds(FixEverySeconds);
			events.Add(new TrackEvent(Now, new GpsFix(new GeoPoint(Position.Latitude + north, Position.Longitude + east), accuracyMetres, reportsSpeed ? speed : null, Now), null));
		}

		return this;
	}

	/// <summary>
	/// Lets time pass with no fix at all, as in a tunnel or an underground car park.
	/// </summary>
	/// <param name="seconds">How long no fix arrives.</param>
	/// <returns>This sequence, to chain the next stretch.</returns>
	public FixSequence Gap(int seconds)
	{
		Now = Now.AddSeconds(seconds);
		return this;
	}

	/// <summary>
	/// Reports that an activity started.
	/// </summary>
	/// <param name="activity">The activity.</param>
	/// <param name="secondsLate">How long before now it really started; the platform reports late.</param>
	/// <returns>This sequence, to chain the next stretch.</returns>
	public FixSequence Enter(MotionActivity activity, int secondsLate = 0) => Transition(activity, entered: true, secondsLate);

	/// <summary>
	/// Reports that an activity ended.
	/// </summary>
	/// <param name="activity">The activity.</param>
	/// <param name="secondsLate">How long before now it really ended; the platform reports late.</param>
	/// <returns>This sequence, to chain the next stretch.</returns>
	public FixSequence Leave(MotionActivity activity, int secondsLate = 0) => Transition(activity, entered: false, secondsLate);
	#endregion

	#region Private Helpers
	/// <summary>
	/// Adds a transition that arrives now and happened a while ago.
	/// </summary>
	/// <param name="activity">The activity.</param>
	/// <param name="entered">Whether the activity started.</param>
	/// <param name="secondsLate">How long before now it really happened.</param>
	/// <returns>This sequence, to chain the next stretch.</returns>
	private FixSequence Transition(MotionActivity activity, bool entered, int secondsLate)
	{
		events.Add(new TrackEvent(Now, null, new MotionTransition(activity, entered, Now.AddSeconds(-secondsLate))));
		return this;
	}
	#endregion
}
