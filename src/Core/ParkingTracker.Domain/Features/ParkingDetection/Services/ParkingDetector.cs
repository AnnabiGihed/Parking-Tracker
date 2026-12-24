using ParkingTracker.Domain.Features.ParkingDetection.ValueObjects;
using ParkingTracker.Domain.Features.ParkingDetection.ValueObjects.Motion;
using ParkingTracker.Domain.Features.Shared.Services.Geo;

namespace ParkingTracker.Domain.Features.ParkingDetection.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : Recognises that the user has parked after a car trip (ADR-0033). It is fed good fixes (accuracy of 25 m or better)
///              and activity transitions, and asked about the time explicitly, so it needs no clock or timer. A trip counts only
///              when it is confirmed: with an in-vehicle transition, 15 seconds at driving speed (5.5 m/s) and a fix 300 m from
///              where the trip began; without one, 30 seconds at driving speed and 300 m. A phone that sits on a desk, walks or
///              runs never confirms a trip, whatever the jitter of its position. After a confirmed trip, with driving evidence less
///              than 20 minutes old and no report in the last 10 minutes, the user has parked when the user starts walking after
///              leaving the vehicle (activity path), when the phone stayed within 25 m of one place for 3 minutes while fixes kept
///              coming (still path), or when the phone stood still for 20 seconds, then stayed at walking pace or slower for 3
///              minutes and got 40 m away (walk-away path). The still and walk-away paths wait while the phone is in a vehicle.
///              The place reported is where the car stopped, refined by <see cref="StopPositionEstimator"/>. Beside that place it
///              tells where the signal was lost while driving (<see cref="FindSignalLoss"/>), the sign of a car park (ADR-0055).
/// </summary>
public sealed class ParkingDetector
{
	#region Constants
	/// <summary>
	/// Speed in metres per second from which the phone counts as driving.
	/// </summary>
	public const double DrivingSpeed = 5.5;

	/// <summary>
	/// Speed in metres per second (about 9 km/h) above which the phone is in a moving vehicle rather than on foot.
	/// </summary>
	public const double WalkingSpeed = 2.5;

	/// <summary>
	/// Speed in metres per second above which a reading is a glitch of the receiver, not a movement (about 200 km/h).
	/// </summary>
	public const double GlitchSpeed = 55;

	/// <summary>
	/// The accuracy radius in metres from which a fix is good enough to count as evidence of movement or of stillness.
	/// </summary>
	public const double MaxAccuracyMetres = 25;

	/// <summary>
	/// Distance in metres from the place where the phone stopped beyond which the phone counts as having moved.
	/// </summary>
	public const double StillRadius = 25;

	/// <summary>
	/// The distance in metres between two fixes from which a speed is derived even when they are less than <see cref="DerivedBaseline"/> apart.
	/// </summary>
	public const double DerivedBaselineMetres = 50;

	/// <summary>
	/// How many fixes in a row must go faster than <see cref="WalkingSpeed"/> for the phone to count as in a moving vehicle.
	/// </summary>
	public const int FastFixesForVehicle = 2;

	/// <summary>
	/// Distance in metres that a confirmed trip must have covered from where it began.
	/// </summary>
	public const double TripDistance = 300;

	/// <summary>
	/// Distance in metres from the car stop at which the user counts as having walked away from the car.
	/// </summary>
	public const double WalkAwayDistance = 40;

	/// <summary>
	/// Distance in metres from the place where the signal was lost beyond which a fix shows that the car drove on, out of a tunnel for example.
	/// </summary>
	public const double DroveOnDistance = 200;
	#endregion

	#region Static Instances
	/// <summary>
	/// How long the phone must stay within <see cref="StillRadius"/> of one place after a trip for the still path to report.
	/// </summary>
	public static readonly TimeSpan StillFor = TimeSpan.FromMinutes(3);

	/// <summary>
	/// How long the phone must stand still for the place to count as a stop of the car the user may have left.
	/// </summary>
	public static readonly TimeSpan MinimumStop = TimeSpan.FromSeconds(20);

	/// <summary>
	/// How long the phone must stay at walking pace or slower after a stop before the user counts as having left the car.
	/// </summary>
	public static readonly TimeSpan LeftCarAfter = TimeSpan.FromMinutes(3);

	/// <summary>
	/// How recent the last driving evidence must be for the stop to count as parking.
	/// </summary>
	public static readonly TimeSpan DrivingRecency = TimeSpan.FromMinutes(20);

	/// <summary>
	/// How long after a report the next one is held back.
	/// </summary>
	public static readonly TimeSpan Cooldown = TimeSpan.FromMinutes(10);

	/// <summary>
	/// The time at driving speed that a trip without an in-vehicle transition needs to be confirmed.
	/// </summary>
	public static readonly TimeSpan TripDrivingTime = TimeSpan.FromSeconds(30);

	/// <summary>
	/// The time at driving speed that a trip with an in-vehicle transition needs to be confirmed.
	/// </summary>
	public static readonly TimeSpan ActivityTripDrivingTime = TimeSpan.FromSeconds(15);

	/// <summary>
	/// The longest interval between two driving fixes that counts as driving time; a longer one counts nothing, so that
	/// scattered readings of a jittering position never add up.
	/// </summary>
	public static readonly TimeSpan DrivingIntervalCap = TimeSpan.FromSeconds(5);

	/// <summary>
	/// The shortest time between two fixes from which a speed is derived from their positions.
	/// </summary>
	public static readonly TimeSpan MinimumDerivedInterval = TimeSpan.FromSeconds(3);

	/// <summary>
	/// The time between two fixes from which a speed is derived whatever their distance.
	/// </summary>
	public static readonly TimeSpan DerivedBaseline = TimeSpan.FromSeconds(10);

	/// <summary>
	/// The longest time between two fixes over which a speed is derived from their positions.
	/// </summary>
	public static readonly TimeSpan MaximumDerivedInterval = TimeSpan.FromSeconds(30);

	/// <summary>
	/// The pause in driving after which a trip that is not yet confirmed starts again.
	/// </summary>
	public static readonly TimeSpan TripGap = TimeSpan.FromMinutes(3);

	/// <summary>
	/// How long before an in-vehicle transition a fix may lie to serve as the place where the trip began.
	/// </summary>
	public static readonly TimeSpan AnchorMaxAge = TimeSpan.FromMinutes(10);

	/// <summary>
	/// The longest time without a good fix while the phone stays at one place for the stillness to count; a gap is not stillness.
	/// </summary>
	public static readonly TimeSpan StillFixGap = TimeSpan.FromSeconds(60);

	/// <summary>
	/// How old the last good fix may be when parking is asked for, and how old a fix may be on arrival (a cached one is dropped).
	/// </summary>
	public static readonly TimeSpan MaxFixAge = TimeSpan.FromSeconds(30);

	/// <summary>
	/// The shortest time without a good fix that counts as a lost signal.
	/// </summary>
	public static readonly TimeSpan MinimumSignalLoss = TimeSpan.FromSeconds(20);

	/// <summary>
	/// How long before the signal was lost the car may last have gone at vehicle speed; a longer pause is a stop on the street.
	/// </summary>
	public static readonly TimeSpan DrivingBeforeLoss = TimeSpan.FromSeconds(15);

	/// <summary>
	/// The shortest time between losing the signal and walking that a car park takes; a shorter one is a driver who parked on the
	/// street and went into a building.
	/// </summary>
	public static readonly TimeSpan MinimumTimeToWalk = TimeSpan.FromSeconds(30);
	#endregion

	#region Fields
	/// <summary>
	/// The good fixes of the last <see cref="AnchorMaxAge"/>, oldest first: where a trip began and what a speed is derived from.
	/// </summary>
	private readonly List<GpsFix> history = [];

	/// <summary>
	/// The last good fix received.
	/// </summary>
	private GpsFix? lastGood;

	/// <summary>
	/// The fix where the phone last moved to: it counts as still while it stays within <see cref="StillRadius"/> of it.
	/// </summary>
	private GpsFix? stillAnchor;

	/// <summary>
	/// The longest time between two good fixes since <see cref="stillAnchor"/> was set.
	/// </summary>
	private TimeSpan stillMaxGap;

	/// <summary>
	/// The first place after the last vehicle-speed fix where the phone stood still for <see cref="MinimumStop"/>: where the car
	/// stands when the user walked away from it.
	/// </summary>
	private GpsFix? carStop;

	/// <summary>
	/// How many fixes in a row went faster than <see cref="WalkingSpeed"/>.
	/// </summary>
	private int fastFixes;

	/// <summary>
	/// The last good fix that went faster than <see cref="WalkingSpeed"/>.
	/// </summary>
	private GpsFix? lastVehicleFix;

	/// <summary>
	/// Where the current trip began, or <see langword="null"/> before the trip has a start.
	/// </summary>
	private GpsFix? tripAnchor;

	/// <summary>
	/// Whether the trip began with an in-vehicle transition but no fix is known yet from which it began.
	/// </summary>
	private bool awaitingAnchor;

	/// <summary>
	/// Whether the current trip began with an in-vehicle transition.
	/// </summary>
	private bool activityTrip;

	/// <summary>
	/// The time at driving speed collected for the current trip.
	/// </summary>
	private TimeSpan drivingTime;

	/// <summary>
	/// The moment of the last driving fix of the current trip.
	/// </summary>
	private DateTimeOffset? lastDrivingFixTime;

	/// <summary>
	/// Whether the current trip is confirmed.
	/// </summary>
	private bool confirmed;

	/// <summary>
	/// The last moment of driving evidence: a driving fix or an in-vehicle transition.
	/// </summary>
	private DateTimeOffset? lastDriveEvidence;

	/// <summary>
	/// When the last report was acknowledged.
	/// </summary>
	private DateTimeOffset? lastReport;

	/// <summary>
	/// When the latest in-vehicle enter happened.
	/// </summary>
	private DateTimeOffset? vehicleEnter;

	/// <summary>
	/// When the latest in-vehicle exit happened.
	/// </summary>
	private DateTimeOffset? vehicleExit;

	/// <summary>
	/// When the latest walking or running enter happened.
	/// </summary>
	private DateTimeOffset? walkEnter;

	/// <summary>
	/// The activity entered last, or <see langword="null"/> when it was left again or none was reported.
	/// </summary>
	private MotionActivity? lastEntered;

	/// <summary>
	/// When <see cref="lastEntered"/> was entered.
	/// </summary>
	private DateTimeOffset lastEnteredTime;

	/// <summary>
	/// The last good fix before the signal was lost while driving, or <see langword="null"/> when it was not lost or the car drove on.
	/// </summary>
	private GpsFix? signalLoss;

	/// <summary>
	/// How many fixes in a row since <see cref="signalLoss"/> went as fast as only a vehicle goes.
	/// </summary>
	private int fastFixesSinceLoss;

	/// <summary>
	/// Every moment at which walking began since the trip was last reset. <see cref="walkEnter"/> keeps only the latest one, which would hide a walk right
	/// after the signal was lost.
	/// </summary>
	private readonly List<DateTimeOffset> walkStarts = [];
	#endregion

	#region Properties
	/// <summary>
	/// Gets a value indicating whether an in-vehicle transition was entered and not left since.
	/// </summary>
	public bool IsInVehicle => vehicleEnter is { } entered && (vehicleExit is null || vehicleExit < entered);

	/// <summary>
	/// Gets the last moment of driving evidence of the current trip, or <see langword="null"/> when there is none.
	/// </summary>
	public DateTimeOffset? LastDrivingEvidence => lastDriveEvidence;

	/// <summary>
	/// Gets a value indicating whether the current trip is confirmed.
	/// </summary>
	public bool IsTripConfirmed => confirmed;

	/// <summary>
	/// Gets when the last report was acknowledged, or <see langword="null"/> when none was.
	/// </summary>
	public DateTimeOffset? LastReport => lastReport;

	/// <summary>
	/// Gets when the latest in-vehicle transition was entered, or <see langword="null"/> when none was or a report forgot it.
	/// </summary>
	public DateTimeOffset? VehicleEnteredAt => vehicleEnter;

	/// <summary>
	/// Gets when the latest in-vehicle transition was left, or <see langword="null"/> when none was or a report forgot it.
	/// </summary>
	public DateTimeOffset? VehicleExitedAt => vehicleExit;

	/// <summary>
	/// Gets the last good fix, or <see langword="null"/> when none arrived.
	/// </summary>
	public GpsFix? LastGoodFix => lastGood;

	/// <summary>
	/// Gets the last good fix that went faster than <see cref="WalkingSpeed"/>, or <see langword="null"/> when there is none or a
	/// report forgot it.
	/// </summary>
	public GpsFix? LastVehicleFix => lastVehicleFix;

	/// <summary>
	/// Gets where the current trip began (the anchor of ADR-0033), or <see langword="null"/> when it has no start yet.
	/// </summary>
	public GpsFix? TripOrigin => tripAnchor;

	/// <summary>
	/// Gets a value indicating whether a trip is being attempted: it has a start, or an in-vehicle transition waits for one. It is also
	/// true for a confirmed trip, which keeps its start.
	/// </summary>
	public bool HasTripAttempt => tripAnchor is not null || awaitingAnchor;
	#endregion

	#region Public Methods
	/// <summary>
	/// Records a fix. A fix that is not accurate enough, or not newer than the last one, is ignored. A missing or negative device
	/// speed is replaced by the speed to an earlier fix 3 to 30 seconds before.
	/// </summary>
	/// <param name="fix">The new fix.</param>
	/// <exception cref="ArgumentNullException"><paramref name="fix"/> is <see langword="null"/>.</exception>
	public void Observe(GpsFix fix)
	{
		ArgumentNullException.ThrowIfNull(fix);
		if (fix.AccuracyMetres > MaxAccuracyMetres || (lastGood is not null && fix.Time <= lastGood.Time))
		{
			return;
		}

		var speed = GetSpeed(fix);
		TrackSignalLoss(fix, speed);
		TrackStillness(fix);

		// One fast reading is not a vehicle: the fused provider fills in a speed from the scatter of a parked phone, and one such spike
		// would restart the still time again and again. A vehicle is fast for two fixes in a row.
		fastFixes = speed > WalkingSpeed ? fastFixes + 1 : 0;
		if (fastFixes >= FastFixesForVehicle)
		{
			// Recorded after the stillness above, so that a car driving off a red light forgets that stop.
			lastVehicleFix = fix;
			carStop = null;
			stillAnchor = fix;
			stillMaxGap = TimeSpan.Zero;
		}

		// A cached position from long before the transition is no start of this trip; the next real fix is.
		if (awaitingAnchor && !IsCycling && (vehicleEnter is not { } entered || entered - fix.Time <= AnchorMaxAge))
		{
			tripAnchor = fix;
			awaitingAnchor = false;
		}

		if (speed >= DrivingSpeed)
		{
			RecordDriving(fix);
		}

		Remember(fix);
		ConfirmTrip(fix);
	}

	/// <summary>
	/// Records a change of physical activity. Transitions arrive late and in batches, so each is applied by its own time, not by the
	/// moment it arrived.
	/// </summary>
	/// <param name="transition">The change.</param>
	/// <exception cref="ArgumentNullException"><paramref name="transition"/> is <see langword="null"/>.</exception>
	public void ObserveActivity(MotionTransition transition)
	{
		ArgumentNullException.ThrowIfNull(transition);

		// A transition that happened before the last report belongs to the stop that was reported: it must not start a new trip.
		if (lastReport is { } reported && transition.Time <= reported)
		{
			return;
		}

		NoteEntered(transition);
		switch (transition.Activity)
		{
			case MotionActivity.InVehicle when transition.Entered:
				EnterVehicle(transition.Time);
				break;
			case MotionActivity.InVehicle:
				ExitVehicle(transition.Time);
				break;
			case MotionActivity.OnBicycle when transition.Entered:
				ResetTrip();
				break;
			case MotionActivity.Walking or MotionActivity.Running when transition.Entered:
				walkEnter = Latest(walkEnter, transition.Time);
				walkStarts.Add(transition.Time);
				break;
			default:
				// Leaving these, and standing still, say nothing about a car: a still phone is also a red light or a jam.
				break;
		}
	}

	/// <summary>
	/// Finds where the user has parked, without changing the detector. Call <see cref="AcknowledgeParked"/> once the
	/// parking has been handled, so the same stop is not reported again.
	/// </summary>
	/// <param name="now">The current time.</param>
	/// <returns>Where the car stands, or <see langword="null"/> when the user has not parked.</returns>
	public GpsFix? GetParkedFix(DateTimeOffset now)
	{
		if (!confirmed || lastGood is null || lastDriveEvidence is not { } evidence || now - evidence >= DrivingRecency)
		{
			return null;
		}

		if (lastReport is { } reported && now - reported < Cooldown)
		{
			return null;
		}

		var found = FindByActivity();
		if (found is null && !IsInVehicle)
		{
			found = FindByStillness(now) ?? FindByWalkingAway(now);
		}

		return found is null ? null : StopPositionEstimator.Estimate(history, found, lastVehicleFix?.Time ?? found.Time, walkEnter);
	}

	/// <summary>
	/// Finds where the signal was lost while driving, without changing the detector. It is a sign that the car went into a car park when
	/// <see cref="GetParkedFix"/> reports a parking (ADR-0055), and says nothing before that: a tunnel begins the same way.
	/// </summary>
	/// <param name="now">The current time.</param>
	/// <returns>The last good fix before the loss, or <see langword="null"/> when the signal was not lost, the car drove on afterwards, or
	/// the user left the vehicle right before the loss or walked right before or after it.</returns>
	public GpsFix? FindSignalLoss(DateTimeOffset now)
	{
		var loss = IsLostUntil(now) ? lastGood : signalLoss;
		if (loss is null || (loss == signalLoss && HasRiddenAgainSinceLoss))
		{
			return null;
		}

		// An earlier exit is a mistake of the phone: the car still went at vehicle speed after it.
		var stoppedDriving = loss.Time - DrivingBeforeLoss;
		var exitedBefore = !IsInVehicle && vehicleExit > stoppedDriving && vehicleExit < loss.Time;
		var walkedTooSoon = walkStarts.Exists(walked => walked > stoppedDriving && walked < loss.Time + MinimumTimeToWalk);
		return exitedBefore || walkedTooSoon ? null : loss;
	}

	/// <summary>
	/// Describes what the detector knows and what it waits for, without changing it, for the logs and the debug hooks.
	/// </summary>
	/// <param name="now">The current time.</param>
	/// <returns>The snapshot.</returns>
	public ParkingDetectorSnapshot Describe(DateTimeOffset now)
	{
		var distance = tripAnchor is not null && lastGood is not null ? GeoMath.Distance(lastGood.Point, tripAnchor.Point) : (double?)null;
		var stillAge = stillAnchor is not null && lastGood is not null ? (lastGood.Time - stillAnchor.Time).TotalSeconds : (double?)null;
		var cooldown = lastReport is { } reported ? Math.Max(0, (Cooldown - (now - reported)).TotalSeconds) : 0;
		return new ParkingDetectorSnapshot(
			confirmed,
			drivingTime.TotalSeconds,
			distance,
			stillAge,
			lastGood is null ? null : (now - lastGood.Time).TotalSeconds,
			lastGood?.AccuracyMetres,
			cooldown,
			IsInVehicle,
			DescribeWaiting(now, cooldown));
	}

	/// <summary>
	/// Ends the trip, so <see cref="GetParkedFix"/> reports nothing until a new trip is confirmed and the cooldown has passed.
	/// </summary>
	/// <param name="now">The current time, from which the cooldown counts.</param>
	public void AcknowledgeParked(DateTimeOffset now)
	{
		lastReport = now;
		ResetTrip();

		// The stop was reported, so the user is out of the vehicle even when the platform never said so.
		vehicleEnter = null;
		vehicleExit = null;
	}

	/// <summary>
	/// Holds the next report back for the cooldown after a report that an earlier detector made, for example before the service was
	/// restarted.
	/// </summary>
	/// <param name="reportedAt">When that report was acknowledged.</param>
	public void RestoreLastReport(DateTimeOffset reportedAt)
	{
		lastReport = reportedAt;
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Says in words what the detector waits for.
	/// </summary>
	/// <param name="now">The current time.</param>
	/// <param name="cooldownSeconds">How long a report is still held back.</param>
	/// <returns>The reason no parking is reported yet.</returns>
	private string DescribeWaiting(DateTimeOffset now, double cooldownSeconds)
	{
		if (!confirmed)
		{
			return "no confirmed trip yet"; // not-user-text: waiting reason for the log and the test hooks, never shown to a user
		}

		if (lastDriveEvidence is not { } evidence || now - evidence >= DrivingRecency)
		{
			return "driving evidence too old"; // not-user-text: waiting reason for the log and the test hooks, never shown to a user
		}

		if (cooldownSeconds > 0)
		{
			return "cooldown after the last report"; // not-user-text: waiting reason for the log and the test hooks, never shown to a user
		}

		if (IsInVehicle)
		{
			return "in a vehicle: waiting for the exit and walking"; // not-user-text: waiting reason for the log and the test hooks, never shown to a user
		}

		var still = stillAnchor is not null && lastGood is not null ? (lastGood.Time - stillAnchor.Time).TotalSeconds : 0;
		return lastGood is null || now - lastGood.Time > MaxFixAge
			? "no fresh fix" // not-user-text: waiting reason for the log and the test hooks, never shown to a user
			: $"still for {still:0} of {StillFor.TotalSeconds:0} s (largest gap {stillMaxGap.TotalSeconds:0} s)"; // not-user-text: waiting reason for the log and the test hooks, never shown to a user
	}

	/// <summary>
	/// Gets a value indicating whether the user was last reported on a bicycle, which is never a car trip.
	/// </summary>
	private bool IsCycling => lastEntered == MotionActivity.OnBicycle;

	/// <summary>
	/// Gets a value indicating whether the user started walking after the signal was lost.
	/// </summary>
	private bool HasWalkedSinceLoss => signalLoss is not null && walkEnter > signalLoss.Time;

	/// <summary>
	/// Gets a value indicating whether a new ride began after that walk, so that the car, or another one, is somewhere else by now.
	/// </summary>
	private bool HasRiddenAgainSinceLoss => HasWalkedSinceLoss && vehicleEnter > walkEnter;

	/// <summary>
	/// Gives the largest of a moment that may be missing and another moment.
	/// </summary>
	/// <param name="current">The moment so far, or <see langword="null"/>.</param>
	/// <param name="candidate">The moment to compare.</param>
	/// <returns>The later moment.</returns>
	private static DateTimeOffset Latest(DateTimeOffset? current, DateTimeOffset candidate)
	{
		return current is { } known && known > candidate ? known : candidate;
	}

	/// <summary>
	/// Gives the speed of a fix: the device speed, or when missing or negative the speed to an earlier fix 3 to 30 seconds before.
	/// </summary>
	/// <param name="fix">The new fix.</param>
	/// <returns>The speed in metres per second, or <see langword="null"/> when it cannot be known or is a glitch.</returns>
	private double? GetSpeed(GpsFix fix)
	{
		var speed = fix.SpeedMetresPerSecond is >= 0 ? fix.SpeedMetresPerSecond : DeriveSpeed(fix);
		return speed > GlitchSpeed ? null : speed;
	}

	/// <summary>
	/// Derives the speed from the distance to the newest earlier fix that is far enough back to tell movement from the scatter of
	/// the positions: at least <see cref="DerivedBaseline"/> older, or at least <see cref="DerivedBaselineMetres"/> away (and then at
	/// least <see cref="MinimumDerivedInterval"/> older), less the larger of the two accuracies.
	/// </summary>
	/// <param name="fix">The new fix.</param>
	/// <returns>The speed in metres per second, or <see langword="null"/> when no such earlier fix is at most 30 seconds older.</returns>
	private double? DeriveSpeed(GpsFix fix)
	{
		for (var index = history.Count - 1; index >= 0; index--)
		{
			var elapsed = fix.Time - history[index].Time;
			if (elapsed < MinimumDerivedInterval)
			{
				continue;
			}

			if (elapsed > MaximumDerivedInterval)
			{
				return null;
			}

			// A short baseline lets the scatter of a parked phone look like movement (2 to 3 m/s with fixes 8 m off), so the baseline is
			// 10 seconds, or 50 m of distance, which a drive covers in 6 seconds at 30 km/h and the scatter never reaches.
			var distance = GeoMath.Distance(fix.Point, history[index].Point);
			if (elapsed < DerivedBaseline && distance < DerivedBaselineMetres)
			{
				continue;
			}

			var margin = Math.Max(fix.AccuracyMetres, history[index].AccuracyMetres);
			return Math.Max(0, distance - margin) / elapsed.TotalSeconds;
		}

		return null;
	}

	/// <summary>
	/// Remembers where the signal was lost when a fix ends a long pause, and forgets it when the fixes show that the car drove on
	/// or a new ride began after a walk.
	/// </summary>
	/// <param name="fix">The new fix.</param>
	/// <param name="speed">The speed of the fix, or <see langword="null"/> when unknown.</param>
	private void TrackSignalLoss(GpsFix fix, double? speed)
	{
		if (HasRiddenAgainSinceLoss)
		{
			signalLoss = null;
		}

		if (IsLostUntil(fix.Time))
		{
			signalLoss = lastGood;
			fastFixesSinceLoss = 0;
		}

		if (signalLoss is null)
		{
			return;
		}

		// On foot the distance says nothing about the car, and a burst of speed is scatter unless it is as fast as driving. The phone can
		// report a walk by mistake in a jam, so driving still counts.
		var isFast = HasWalkedSinceLoss ? speed >= DrivingSpeed : speed > WalkingSpeed;
		fastFixesSinceLoss = isFast ? fastFixesSinceLoss + 1 : 0;
		var isFarAway = !HasWalkedSinceLoss && GeoMath.Distance(fix.Point, signalLoss.Point) > DroveOnDistance;
		if (fastFixesSinceLoss >= FastFixesForVehicle || isFarAway)
		{
			signalLoss = null;
		}
	}

	/// <summary>
	/// Tells whether the signal has been lost since the last good fix, while the car was driving.
	/// </summary>
	/// <param name="until">The moment up to which no good fix came.</param>
	/// <returns><see langword="true"/> when the pause is long enough and the car went at vehicle speed right before it.</returns>
	private bool IsLostUntil(DateTimeOffset until)
	{
		return confirmed
			&& !HasWalkedSinceLoss
			&& lastGood is not null
			&& lastVehicleFix is not null
			&& until - lastGood.Time >= MinimumSignalLoss
			&& lastGood.Time - lastVehicleFix.Time <= DrivingBeforeLoss;
	}

	/// <summary>
	/// Moves the still anchor when the phone left it, and remembers the largest pause between fixes while the phone stays.
	/// </summary>
	/// <param name="fix">The new fix.</param>
	private void TrackStillness(GpsFix fix)
	{
		if (stillAnchor is null || GeoMath.Distance(fix.Point, stillAnchor.Point) > StillRadius)
		{
			RememberCarStop();
			stillAnchor = fix;
			stillMaxGap = TimeSpan.Zero;
		}
		else if (lastGood is not null)
		{
			var gap = fix.Time - lastGood.Time;
			stillMaxGap = gap > stillMaxGap ? gap : stillMaxGap;
		}
	}

	/// <summary>
	/// Keeps the place the phone is leaving as the car stop when it stood still there long enough and no car stop is known since the
	/// last vehicle-speed fix.
	/// </summary>
	private void RememberCarStop()
	{
		if (carStop is null && stillAnchor is not null && lastGood is not null && lastGood.Time - stillAnchor.Time >= MinimumStop)
		{
			carStop = stillAnchor;
		}
	}

	/// <summary>
	/// Adds a driving fix to the current trip: starts the trip at it when it has no start, and adds the interval since the previous
	/// driving fix to the driving time when that interval is short.
	/// </summary>
	/// <param name="fix">The driving fix.</param>
	private void RecordDriving(GpsFix fix)
	{
		if (IsCycling)
		{
			return;
		}

		if (confirmed && lastDriveEvidence is { } evidence && fix.Time - evidence >= DrivingRecency)
		{
			ResetTrip();
		}

		if (!confirmed && lastDrivingFixTime is { } previous && fix.Time - previous > TripGap)
		{
			ResetAttempt();
		}

		tripAnchor ??= fix;
		if (lastDrivingFixTime is { } last && fix.Time - last <= DrivingIntervalCap)
		{
			drivingTime += fix.Time - last;
		}

		lastDrivingFixTime = fix.Time;
		lastDriveEvidence = Latest(lastDriveEvidence, fix.Time);
	}

	/// <summary>
	/// Confirms the trip when it collected enough driving time and the fix is far enough from where it began.
	/// </summary>
	/// <param name="fix">The new fix.</param>
	private void ConfirmTrip(GpsFix fix)
	{
		if (confirmed || IsCycling || tripAnchor is null)
		{
			return;
		}

		var required = activityTrip ? ActivityTripDrivingTime : TripDrivingTime;
		if (drivingTime >= required && GeoMath.Distance(fix.Point, tripAnchor.Point) >= TripDistance)
		{
			confirmed = true;
		}
	}

	/// <summary>
	/// Stores a good fix as the last one and in the history, which is cut to <see cref="AnchorMaxAge"/>.
	/// </summary>
	/// <param name="fix">The new fix.</param>
	private void Remember(GpsFix fix)
	{
		lastGood = fix;
		history.Add(fix);
		history.RemoveAll(old => fix.Time - old.Time > AnchorMaxAge);
	}

	/// <summary>
	/// Starts a trip that an in-vehicle transition announced: its start is the last fix before the transition, or when there is none,
	/// the next good fix.
	/// </summary>
	/// <param name="time">When the user entered the vehicle.</param>
	private void EnterVehicle(DateTimeOffset time)
	{
		vehicleEnter = Latest(vehicleEnter, time);
		lastDriveEvidence = Latest(lastDriveEvidence, time);
		if (confirmed || IsCycling)
		{
			return;
		}

		activityTrip = true;
		tripAnchor = history.LastOrDefault(fix => fix.Time <= time && time - fix.Time <= AnchorMaxAge) ?? tripAnchor;
		awaitingAnchor = tripAnchor is null;
	}

	/// <summary>
	/// Records that the user left the vehicle; a trip that was not confirmed by then is dropped.
	/// </summary>
	/// <param name="time">When the user left the vehicle.</param>
	private void ExitVehicle(DateTimeOffset time)
	{
		vehicleExit = Latest(vehicleExit, time);
		lastDriveEvidence = Latest(lastDriveEvidence, time);
		if (!confirmed && !IsInVehicle)
		{
			ResetAttempt();
		}
	}

	/// <summary>
	/// Remembers the activity that was entered last, and forgets it when it was left again.
	/// </summary>
	/// <param name="transition">The change.</param>
	private void NoteEntered(MotionTransition transition)
	{
		if (transition.Time < lastEnteredTime)
		{
			return;
		}

		if (transition.Entered)
		{
			lastEntered = transition.Activity;
			lastEnteredTime = transition.Time;
		}
		else if (lastEntered == transition.Activity)
		{
			lastEntered = null;
			lastEnteredTime = transition.Time;
		}
	}

	/// <summary>
	/// Drops a trip that was not confirmed, so that the next driving fix starts a new one.
	/// </summary>
	private void ResetAttempt()
	{
		tripAnchor = null;
		awaitingAnchor = false;
		activityTrip = false;
		drivingTime = TimeSpan.Zero;
		lastDrivingFixTime = null;
	}

	/// <summary>
	/// Drops the trip, confirmed or not, and everything that was learned about where the car stopped.
	/// </summary>
	private void ResetTrip()
	{
		ResetAttempt();
		confirmed = false;
		carStop = null;
		lastVehicleFix = null;
		signalLoss = null;
		walkEnter = null;
		walkStarts.Clear();
		lastDriveEvidence = null;
	}

	/// <summary>
	/// Finds the car when the user started walking after leaving the vehicle, or after the car stood still for a while.
	/// </summary>
	/// <returns>Where the car stands, or <see langword="null"/> when the activity path does not apply.</returns>
	private GpsFix? FindByActivity()
	{
		if (walkEnter is not { } walked || (vehicleEnter is { } entered && walked <= entered))
		{
			return null;
		}

		var exited = vehicleExit is { } left && (vehicleEnter is null || left >= vehicleEnter);
		return exited || HasStopBefore(walked) ? ParkedPlace() : null;
	}

	/// <summary>
	/// Finds the car when the phone stayed within <see cref="StillRadius"/> of one place for <see cref="StillFor"/> and good fixes
	/// kept coming: a gap in the fixes, like a tunnel, is not stillness.
	/// </summary>
	/// <param name="now">The current time.</param>
	/// <returns>Where the car stands, or <see langword="null"/> when the still path does not apply.</returns>
	private GpsFix? FindByStillness(DateTimeOffset now)
	{
		if (stillAnchor is null || lastGood is null || now - lastGood.Time > MaxFixAge || stillMaxGap > StillFixGap)
		{
			return null;
		}

		return lastGood.Time - stillAnchor.Time >= StillFor ? stillAnchor : null;
	}

	/// <summary>
	/// Finds the car when the phone stood still for <see cref="MinimumStop"/>, then stayed at walking pace or slower for
	/// <see cref="LeftCarAfter"/> and got <see cref="WalkAwayDistance"/> away from that stop.
	/// </summary>
	/// <param name="now">The current time.</param>
	/// <returns>Where the car stands, or <see langword="null"/> when the walk-away path does not apply.</returns>
	private GpsFix? FindByWalkingAway(DateTimeOffset now)
	{
		if (carStop is null || lastVehicleFix is null || lastGood is null || now - lastGood.Time > MaxFixAge)
		{
			return null;
		}

		var left = now - lastVehicleFix.Time >= LeftCarAfter;
		return left && GeoMath.Distance(lastGood.Point, carStop.Point) >= WalkAwayDistance ? carStop : null;
	}

	/// <summary>
	/// Tells whether the car stood still for <see cref="MinimumStop"/> at a place the phone reached before the given moment.
	/// </summary>
	/// <param name="time">The moment the user started walking.</param>
	/// <returns><see langword="true"/> when such a stop is known.</returns>
	private bool HasStopBefore(DateTimeOffset time)
	{
		if (carStop is { } stop && stop.Time <= time)
		{
			return true;
		}

		return stillAnchor is { } anchor && lastGood is not null && anchor.Time <= time && lastGood.Time - anchor.Time >= MinimumStop;
	}

	/// <summary>
	/// Gives the place where the car stands for the activity path: the car stop, else the place the phone stood still, else the last
	/// place the phone went at vehicle speed (an underground car park the fixes never reached), else the last good fix.
	/// </summary>
	/// <returns>The fix of the place.</returns>
	private GpsFix? ParkedPlace()
	{
		if (carStop is not null)
		{
			return carStop;
		}

		if (stillAnchor is { } anchor && lastGood is not null && lastGood.Time - anchor.Time >= MinimumStop)
		{
			return anchor;
		}

		return lastVehicleFix ?? lastGood;
	}
	#endregion
}
