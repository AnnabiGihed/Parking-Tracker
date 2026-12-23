using ParkingTracker.Domain.Features.ParkingDetection.Services;
using ParkingTracker.Domain.Features.ParkingDetection.ValueObjects;
using ParkingTracker.Domain.Features.ParkingDetection.ValueObjects.Motion;
using ParkingTracker.Domain.Features.Shared.Services.Geo;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using ParkingTracker.Domain.Tests.Features.ParkingDetection.TestDoubles;
using ParkingTracker.Domain.Tests.Features.Shared.TestDoubles;

namespace ParkingTracker.Domain.Tests.Features.ParkingDetection.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : Unit tests for <see cref="ParkingDetector"/> (ADR-0033) with outings built by <see cref="FixSequence"/>: a phone that sits
///              with jittering fixes, walks or runs never parks; a confirmed car trip, short or long, with or without activity
///              transitions, is reported once, at the place where the car stopped, by the still, walk-away or activity path; red
///              lights, jams, a lone "left the vehicle", a tunnel and a bicycle are not parkings; a report is not repeated and the
///              next one waits ten minutes.
/// </summary>
public sealed class ParkingDetectorTests
{
	#region Constants
	/// <summary>
	/// The latitude of the place the tests start from.
	/// </summary>
	private const double Latitude = 50.85;

	/// <summary>
	/// The longitude of the place the tests start from.
	/// </summary>
	private const double Longitude = 4.35;

	/// <summary>
	/// The speed of a calm walk in metres per second.
	/// </summary>
	private const double WalkingPace = 1.4;
	#endregion

	#region Static Instances
	/// <summary>
	/// The moment the outings start.
	/// </summary>
	private static readonly DateTimeOffset Start = RuleBuilder.At("2026-11-16T10:00:00Z");
	#endregion

	#region Test Infrastructure
	/// <summary>
	/// Starts an outing at the place and moment the tests share.
	/// </summary>
	/// <returns>An empty sequence.</returns>
	private static FixSequence Outing() => new(Start, new GeoPoint(Latitude, Longitude));

	/// <summary>
	/// Replays an outing as the background watcher does: events arrive in order, every 15 seconds the detector is asked whether the
	/// user parked, and every parking it reports is acknowledged.
	/// </summary>
	/// <param name="outing">The outing to replay.</param>
	/// <param name="secondsAfter">How long to keep looking once the outing ended.</param>
	/// <returns>The parkings reported, with the moment of the look that found each.</returns>
	private static List<(DateTimeOffset Time, GpsFix Fix)> Watch(FixSequence outing, int secondsAfter = 0)
	{
		var detector = new ParkingDetector();
		var reports = new List<(DateTimeOffset Time, GpsFix Fix)>();
		var next = 0;
		var end = outing.Now.AddSeconds(secondsAfter);
		for (var now = Start; now <= end; now = now.AddSeconds(15))
		{
			for (; next < outing.Events.Count && outing.Events[next].Arrival <= now; next++)
			{
				Feed(detector, outing.Events[next]);
			}

			var parked = detector.GetParkedFix(now);
			if (parked is not null)
			{
				reports.Add((now, parked));
				detector.AcknowledgeParked(now);
			}
		}

		return reports;
	}

	/// <summary>
	/// Hands one event of an outing to the detector.
	/// </summary>
	/// <param name="detector">The detector.</param>
	/// <param name="item">The event.</param>
	private static void Feed(ParkingDetector detector, TrackEvent item)
	{
		if (item.Fix is not null)
		{
			detector.Observe(item.Fix);
		}

		if (item.Transition is not null)
		{
			detector.ObserveActivity(item.Transition);
		}
	}

	/// <summary>
	/// Hands a whole outing to a detector at once.
	/// </summary>
	/// <param name="outing">The outing.</param>
	/// <returns>The detector that has seen everything.</returns>
	private static ParkingDetector Replay(FixSequence outing)
	{
		var detector = new ParkingDetector();
		foreach (var item in outing.Events)
		{
			Feed(detector, item);
		}

		return detector;
	}

	/// <summary>
	/// Drives a trip that the in-vehicle transition announces 20 seconds late, from a stand where the phone was already followed.
	/// </summary>
	/// <param name="outing">The outing to extend.</param>
	/// <param name="driveSeconds">How long the car drives at 30 km/h.</param>
	/// <returns>The extended outing.</returns>
	private static FixSequence DriveWithTransition(FixSequence outing, int driveSeconds)
	{
		return outing.Stand(40).Drive(20, 30).Enter(MotionActivity.InVehicle, secondsLate: 20).Drive(driveSeconds - 20, 30);
	}

	/// <summary>
	/// Asserts that a report names the place where the car stopped.
	/// </summary>
	/// <param name="report">The reported fix.</param>
	/// <param name="spot">Where the car stopped.</param>
	private static void ShouldBeAt(GpsFix report, GeoPoint spot)
	{
		GeoMath.Distance(report.Point, spot).Should().BeLessThanOrEqualTo(ParkingDetector.StillRadius);
	}
	#endregion

	#region Phone That Does Not Drive Tests
	/// <summary>
	/// Verifies that a phone sitting indoors for an hour never parks, however far the fixes jump and without a device speed.
	/// </summary>
	/// <param name="jumpMetres">How far each fix jumps.</param>
	[Theory]
	[InlineData(30)]
	[InlineData(45)]
	[InlineData(60)]
	public void Watch_SittingStillWithJumpingFixes_ShouldNeverReportParked(double jumpMetres)
	{
		var outing = Outing().WithoutDeviceSpeed().WithAccuracy(10).Jitter(3600, jumpMetres);

		Watch(outing).Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that fixes with poor accuracy are no evidence at all, even when the device claims a driving speed.
	/// </summary>
	[Fact]
	public void Watch_SittingStillWithPoorAccuracyAndClaimedSpeed_ShouldNeverReportParked()
	{
		var outing = Outing().WithAccuracy(45).Jitter(1800, 60, claimedSpeed: 20);

		Watch(outing).Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that a device speed that claims driving while the position only jumps a few dozen metres never confirms a trip: the
	/// trip needs 300 m.
	/// </summary>
	[Fact]
	public void Watch_SittingStillWithGoodAccuracyAndClaimedDrivingSpeed_ShouldNeverReportParked()
	{
		var outing = Outing().WithAccuracy(10).Jitter(3600, 50, claimedSpeed: 15);

		Watch(outing).Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that a speed above 55 m/s is a glitch and counts for nothing.
	/// </summary>
	[Fact]
	public void Watch_GlitchSpeed_ShouldNeverReportParked()
	{
		var outing = Outing().Jitter(1800, 20, claimedSpeed: 80).Stand(600);

		Watch(outing).Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that twenty minutes of walking, with and without a device speed, never parks.
	/// </summary>
	/// <param name="withDeviceSpeed">Whether the fixes carry the speed of the device.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void Watch_WalkingTwentyMinutes_ShouldNeverReportParked(bool withDeviceSpeed)
	{
		var outing = Outing();
		if (!withDeviceSpeed)
		{
			outing.WithoutDeviceSpeed();
		}

		outing.Walk(1200, WalkingPace).Stand(300);

		Watch(outing).Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that running never parks.
	/// </summary>
	[Fact]
	public void Watch_RunningTwentyMinutes_ShouldNeverReportParked()
	{
		var outing = Outing().Move(1200, 3.2).Stand(300);

		Watch(outing).Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that fixes with poor accuracy during a real drive do not make a trip.
	/// </summary>
	[Fact]
	public void Watch_DriveWithPoorAccuracy_ShouldNeverReportParked()
	{
		var outing = Outing().WithAccuracy(40).Drive(300, 30).Stand(600);

		Watch(outing).Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that a bicycle at 7 m/s with the bicycle activity known is not a car trip.
	/// </summary>
	[Fact]
	public void Watch_BicycleAtSevenMetresPerSecond_ShouldNeverReportParked()
	{
		var outing = Outing().Enter(MotionActivity.OnBicycle).Move(1200, 7).Stand(600);

		Watch(outing).Should().BeEmpty();
	}
	#endregion

	#region Stop Position Tests
	/// <summary>
	/// Verifies that the report comes at the same moment as before, at the place where the car came to rest and not at the last fix
	/// at driving speed a few metres before it.
	/// </summary>
	[Fact]
	public void Watch_CarRollingToRest_ShouldReportAtTheSameTimeAtTheRestingPlace()
	{
		var outing = Outing().Drive(300, 30);
		var lastFastFix = outing.Position;
		var lastFastTime = outing.Now;
		outing.Move(4, 2.4);
		var resting = outing.Position;
		outing.Stand(400);

		var reports = Watch(outing);

		reports.Should().ContainSingle();
		(reports[0].Time - lastFastTime).Should().BeGreaterThanOrEqualTo(ParkingDetector.StillFor)
			.And.BeLessThanOrEqualTo(ParkingDetector.StillFor + TimeSpan.FromSeconds(30));
		GeoMath.Distance(resting, lastFastFix).Should().BeGreaterThan(9);
		GeoMath.Distance(reports[0].Fix.Point, resting).Should().BeLessThan(1);
		reports[0].Fix.Time.Should().Be(lastFastTime);
	}

	/// <summary>
	/// Verifies that the activity path reports the refined place too, without waiting longer.
	/// </summary>
	[Fact]
	public void Watch_ExitAndWalk_ShouldReportTheRestingPlace()
	{
		var outing = DriveWithTransition(Outing(), 300);
		outing.Move(4, 2.4);
		var resting = outing.Position;
		outing.Stand(30).Leave(MotionActivity.InVehicle).Enter(MotionActivity.Walking).Walk(60, WalkingPace);

		var reports = Watch(outing);

		reports.Should().ContainSingle();
		GeoMath.Distance(reports[0].Fix.Point, resting).Should().BeLessThan(1);
	}
	#endregion

	#region Still Path Tests
	/// <summary>
	/// Verifies that a car trip followed by three minutes at the same place is reported once, three minutes after it stopped and
	/// where it stopped.
	/// </summary>
	[Fact]
	public void Watch_DriveThenStillForThreeMinutes_ShouldReportOnceAtTheCar()
	{
		var outing = Outing().Drive(300, 30);
		var parkedAt = outing.Now;
		var spot = outing.Position;
		outing.Stand(400);

		var reports = Watch(outing);

		reports.Should().ContainSingle();
		(reports[0].Time - parkedAt).Should().BeGreaterThanOrEqualTo(ParkingDetector.StillFor)
			.And.BeLessThanOrEqualTo(ParkingDetector.StillFor + TimeSpan.FromSeconds(30));
		ShouldBeAt(reports[0].Fix, spot);
	}

	/// <summary>
	/// Verifies that a parked phone whose fixes scatter a few metres and carry no device speed is still reported after three minutes:
	/// the speed derived from the scatter must not look like movement, which would restart the still time again and again (found on
	/// the emulator, where speed 0 is reported as no speed).
	/// </summary>
	[Fact]
	public void Watch_ParkedWithScatteringFixesAndNoDeviceSpeed_ShouldReportOnceAfterThreeMinutes()
	{
		var outing = Outing().Drive(300, 30);
		var parkedAt = outing.Now;
		var spot = outing.Position;
		outing.WithoutDeviceSpeed().Scatter(400, 8);

		var reports = Watch(outing);

		reports.Should().ContainSingle();
		(reports[0].Time - parkedAt).Should().BeGreaterThanOrEqualTo(ParkingDetector.StillFor)
			.And.BeLessThanOrEqualTo(ParkingDetector.StillFor + TimeSpan.FromSeconds(30));
		ShouldBeAt(reports[0].Fix, spot);
	}

	/// <summary>
	/// Verifies that a parked phone whose scattering fixes now and then report a speed of 4 m/s (the provider derives it from the scatter)
	/// is still reported once: a single fast reading is no vehicle (found on the emulator, where the still time restarted every 90 s).
	/// </summary>
	[Fact]
	public void Watch_ParkedWithOccasionalSpeedSpikes_ShouldReportOnceAfterThreeMinutes()
	{
		var outing = Outing().Drive(300, 30);
		var spot = outing.Position;
		outing.Scatter(400, 6, spikeSpeed: 4);

		var reports = Watch(outing);

		reports.Should().ContainSingle();
		ShouldBeAt(reports[0].Fix, spot);
	}

	/// <summary>
	/// Verifies that two fast readings in a row are a vehicle: driving off from a stop restarts the still time.
	/// </summary>
	[Fact]
	public void Watch_TwoFastFixesInARow_ShouldRestartTheStillTime()
	{
		var outing = Outing().Drive(300, 30).Stand(100).Move(4, 3).Stand(100);

		Watch(outing).Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that a drive at about 30 km/h with no device speed and a poor accuracy of 10 or 15 m still confirms the trip: the
	/// speed derived from the positions must stay above driving speed after the accuracy is taken off.
	/// </summary>
	/// <param name="accuracy">The accuracy of every fix in metres.</param>
	[Theory]
	[InlineData(10)]
	[InlineData(15)]
	public void Watch_DriveAtEightMetresPerSecondWithoutDeviceSpeedAndPoorAccuracy_ShouldConfirmTheTripAndReport(double accuracy)
	{
		var outing = Outing().WithoutDeviceSpeed().WithAccuracy(accuracy).Move(180, 8).Stand(400);

		Watch(outing).Should().ContainSingle();
	}

	/// <summary>
	/// Verifies that a phone sitting with jumps of 30 to 60 m and an accuracy of 15 m never confirms a trip without a device speed.
	/// </summary>
	/// <param name="jumpMetres">How far each fix jumps.</param>
	[Theory]
	[InlineData(30)]
	[InlineData(60)]
	public void Watch_SittingWithJumpsAndPoorAccuracyWithoutDeviceSpeed_ShouldNeverReportParked(double jumpMetres)
	{
		var outing = Outing().WithoutDeviceSpeed().WithAccuracy(15).Jitter(3600, jumpMetres).Scatter(600, 10);

		Watch(outing).Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that a drive without a device speed, fixes every 2 seconds at 12 m/s, still counts as driving and confirms the trip.
	/// </summary>
	[Fact]
	public void Watch_DriveWithoutDeviceSpeed_ShouldStillConfirmTheTripAndReport()
	{
		var outing = Outing().WithoutDeviceSpeed().Move(180, 12).Stand(400);

		Watch(outing).Should().ContainSingle();
	}

	/// <summary>
	/// Verifies that a car stopped for less than three minutes is not parked yet.
	/// </summary>
	[Fact]
	public void Watch_DriveThenStillForTwoMinutes_ShouldNotReport()
	{
		var outing = Outing().Drive(300, 30).Stand(150);

		Watch(outing).Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that a short trip of 500 to 800 m, a minute or two, is reported once, with and without an in-vehicle transition.
	/// </summary>
	/// <param name="withTransition">Whether the platform reported the in-vehicle transition, 20 seconds late.</param>
	/// <param name="driveSeconds">How long the car drives at 30 km/h: 60 s is 500 m, 96 s is 800 m.</param>
	[Theory]
	[InlineData(false, 60)]
	[InlineData(false, 96)]
	[InlineData(true, 60)]
	[InlineData(true, 96)]
	public void Watch_ShortTripThenParked_ShouldReportExactlyOnceAtTheCar(bool withTransition, int driveSeconds)
	{
		var outing = withTransition ? DriveWithTransition(Outing(), driveSeconds) : Outing().Stand(40).Drive(driveSeconds, 30);
		var spot = outing.Position;
		if (withTransition)
		{
			outing.Leave(MotionActivity.InVehicle);
		}

		outing.Stand(600);

		var reports = Watch(outing);

		reports.Should().ContainSingle();
		ShouldBeAt(reports[0].Fix, spot);
	}

	/// <summary>
	/// Verifies that a car stopped three minutes in a jam while the phone knows it is in a vehicle is not reported.
	/// </summary>
	[Fact]
	public void Watch_StillForThreeMinutesWhileInVehicle_ShouldNotReport()
	{
		var outing = DriveWithTransition(Outing(), 120).Stand(300);

		Watch(outing).Should().BeEmpty();
	}
	#endregion

	#region Walk-Away Path Tests
	/// <summary>
	/// Verifies that a user who parks and walks away is reported once, at the car and not where the user walked to.
	/// </summary>
	[Fact]
	public void Watch_DriveThenWalkAway_ShouldReportOnceAtTheCar()
	{
		var outing = Outing().Drive(180, 30);
		var spot = outing.Position;
		outing.Stand(30).Walk(300, WalkingPace);

		var reports = Watch(outing);

		reports.Should().ContainSingle();
		ShouldBeAt(reports[0].Fix, spot);
	}

	/// <summary>
	/// Verifies that stop-and-go traffic at 5 to 10 km/h, then driving on, is never taken for a parking.
	/// </summary>
	[Fact]
	public void Watch_SlowStopAndGoTraffic_ShouldNeverReportParked()
	{
		var outing = Outing().Drive(120, 30);
		for (var minute = 0; minute < 5; minute++)
		{
			outing.Drive(20, 5).Stand(10).Drive(20, 10).Stand(10);
		}

		outing.Drive(60, 30);

		Watch(outing).Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that a jam that creeps at walking pace, with stops of more than 20 seconds, is not a parking while the phone knows it
	/// is in a vehicle.
	/// </summary>
	[Fact]
	public void Watch_JamCreepingAtWalkingPaceWhileInVehicle_ShouldNeverReportParked()
	{
		var outing = DriveWithTransition(Outing(), 120);
		for (var round = 0; round < 8; round++)
		{
			outing.Stand(25).Move(40, 1);
		}

		Watch(outing).Should().BeEmpty();
	}
	#endregion

	#region Activity Path Tests
	/// <summary>
	/// Verifies that leaving the vehicle and starting to walk reports the parking at the car, well before the still path would.
	/// </summary>
	[Fact]
	public void Watch_VehicleExitThenWalkingEnter_ShouldReportAtTheCarBeforeThreeMinutes()
	{
		var outing = DriveWithTransition(Outing(), 180);
		var spot = outing.Position;
		var parkedAt = outing.Now;
		outing.Stand(30).Leave(MotionActivity.InVehicle, secondsLate: 20).Stand(10).Enter(MotionActivity.Walking).Walk(120, WalkingPace);

		var reports = Watch(outing);

		reports.Should().ContainSingle();
		(reports[0].Time - parkedAt).Should().BeLessThan(ParkingDetector.StillFor);
		ShouldBeAt(reports[0].Fix, spot);
	}

	/// <summary>
	/// Verifies that the walking transition arriving before the late vehicle exit still reports once, at the car.
	/// </summary>
	[Fact]
	public void Watch_WalkingEnterArrivesBeforeVehicleExit_ShouldReportOnceAtTheCar()
	{
		var outing = DriveWithTransition(Outing(), 180);
		var spot = outing.Position;
		outing.Stand(30).Enter(MotionActivity.Walking).Leave(MotionActivity.InVehicle, secondsLate: 40).Walk(120, WalkingPace);

		var reports = Watch(outing);

		reports.Should().ContainSingle();
		ShouldBeAt(reports[0].Fix, spot);
	}

	/// <summary>
	/// Verifies that a car left in an underground car park, where the fixes stop, is found through the walking transition and
	/// reported where the last fix was.
	/// </summary>
	[Fact]
	public void Watch_UndergroundCarParkThenWalkingEnter_ShouldReportTheLastPlaceOfTheDrive()
	{
		var outing = DriveWithTransition(Outing(), 180);
		var ramp = outing.Position;
		outing.Gap(300).Leave(MotionActivity.InVehicle, secondsLate: 240).Enter(MotionActivity.Walking, secondsLate: 200).Gap(60);

		var reports = Watch(outing);

		reports.Should().ContainSingle();
		ShouldBeAt(reports[0].Fix, ramp);
	}

	/// <summary>
	/// Verifies that the vehicle exit alone is never a parking: it also happens at a red light, and the car drives on.
	/// </summary>
	[Fact]
	public void Watch_VehicleExitAlone_ShouldNeverReportParked()
	{
		var outing = DriveWithTransition(Outing(), 120).Stand(20).Leave(MotionActivity.InVehicle).Stand(100).Drive(60, 30);

		Watch(outing).Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that a "still" transition alone is never a parking either.
	/// </summary>
	[Fact]
	public void Watch_StillEnterAlone_ShouldNeverReportParked()
	{
		var outing = DriveWithTransition(Outing(), 120).Stand(30).Enter(MotionActivity.Still).Drive(60, 30);

		Watch(outing).Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that the activity path reports for 20 minutes after the last driving evidence and not for longer.
	/// </summary>
	[Fact]
	public void GetParkedFix_ActivityPathAfterTwentyMinutes_ShouldNotReport()
	{
		var outing = DriveWithTransition(Outing(), 180).Stand(30);
		var exit = outing.Now;
		outing.Leave(MotionActivity.InVehicle).Enter(MotionActivity.Walking);
		var detector = Replay(outing);

		detector.GetParkedFix(exit.AddMinutes(19)).Should().NotBeNull();
		detector.GetParkedFix(exit.AddMinutes(20)).Should().BeNull();
	}
	#endregion

	#region Not Parked Tests
	/// <summary>
	/// Verifies that a red light of 60 or 90 seconds, then driving on, is never taken for a parking, with and without an
	/// in-vehicle transition.
	/// </summary>
	/// <param name="redSeconds">How long the light stays red.</param>
	/// <param name="withTransition">Whether the platform reported the in-vehicle transition.</param>
	[Theory]
	[InlineData(60, false)]
	[InlineData(90, false)]
	[InlineData(60, true)]
	[InlineData(90, true)]
	public void Watch_RedLightThenDrivingOn_ShouldNeverReportParked(int redSeconds, bool withTransition)
	{
		var outing = withTransition ? DriveWithTransition(Outing(), 120) : Outing().Drive(120, 30);

		outing.Drive(10, 8).Stand(redSeconds).Drive(10, 10).Drive(60, 30);

		Watch(outing).Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that four minutes without fixes in a tunnel are not stillness, so a drive through it is not a parking.
	/// </summary>
	[Fact]
	public void Watch_TunnelWithoutFixesWhileDriving_ShouldNeverReportParked()
	{
		var outing = Outing().Drive(120, 30).Gap(240).Drive(120, 30);

		Watch(outing).Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that a fix gap of four minutes at the place of the stop is not stillness: nothing proves the phone stayed.
	/// </summary>
	[Fact]
	public void Watch_FixesStopAfterTheStop_ShouldNotReport()
	{
		var outing = Outing().Drive(300, 30).Stand(20).Gap(600);

		Watch(outing).Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that a phone that never drove, or that has seen no fix, is never parked.
	/// </summary>
	[Fact]
	public void GetParkedFix_NeverDroveOrNoFix_ShouldReturnNull()
	{
		var detector = new ParkingDetector();
		detector.GetParkedFix(Start).Should().BeNull();

		var walked = Replay(Outing().Walk(120, WalkingPace).Stand(600));

		walked.GetParkedFix(Start.AddMinutes(30)).Should().BeNull();
	}
	#endregion

	#region Report Once Tests
	/// <summary>
	/// Verifies that a parking is reported once, however long the phone stays at the place.
	/// </summary>
	[Fact]
	public void Watch_StayingForAnHourAfterParking_ShouldReportOnlyOnce()
	{
		var outing = Outing().Drive(300, 30).Stand(3600);

		Watch(outing).Should().ContainSingle();
	}

	/// <summary>
	/// Verifies that after the acknowledgement the same stop is not reported again.
	/// </summary>
	[Fact]
	public void GetParkedFix_AfterAcknowledging_ShouldNotReportAgain()
	{
		var outing = Outing().Drive(300, 30).Stand(400);
		var detector = Replay(outing);
		detector.GetParkedFix(outing.Now).Should().NotBeNull();

		detector.AcknowledgeParked(outing.Now);

		detector.GetParkedFix(outing.Now.AddMinutes(30)).Should().BeNull();
	}

	/// <summary>
	/// Verifies that a second stop shortly after the first waits until ten minutes have passed since the report.
	/// </summary>
	[Fact]
	public void Watch_SecondStopWithinTenMinutes_ShouldWaitForTheCooldown()
	{
		var outing = Outing().Drive(300, 30).Stand(400).Drive(120, 30).Stand(600);

		var reports = Watch(outing);

		reports.Should().HaveCount(2);
		(reports[1].Time - reports[0].Time).Should().BeGreaterThanOrEqualTo(ParkingDetector.Cooldown);
	}

	/// <summary>
	/// Verifies that a second trip an hour later is reported without delay.
	/// </summary>
	[Fact]
	public void Watch_SecondStopAfterTheCooldown_ShouldReportAtOnce()
	{
		var outing = Outing().Drive(300, 30).Stand(3600).Drive(300, 30);
		var secondStop = outing.Now;
		outing.Stand(400);

		var reports = Watch(outing);

		reports.Should().HaveCount(2);
		(reports[1].Time - secondStop).Should().BeLessThanOrEqualTo(ParkingDetector.StillFor + TimeSpan.FromSeconds(30));
	}
	#endregion

	#region Restart And Late Transition Tests
	/// <summary>
	/// Verifies that a vehicle exit that arrives late, after the stop it belongs to was reported, is no driving evidence: it must not
	/// keep the position followed or start a trip.
	/// </summary>
	[Fact]
	public void ObserveActivity_LateVehicleExitAfterAcknowledging_ShouldCreateNoDrivingEvidence()
	{
		var outing = DriveWithTransition(Outing(), 120).Stand(30).Enter(MotionActivity.Walking).Walk(60, WalkingPace);
		var detector = Replay(outing);
		detector.GetParkedFix(outing.Now).Should().NotBeNull();
		detector.AcknowledgeParked(outing.Now);

		detector.ObserveActivity(new MotionTransition(MotionActivity.InVehicle, false, outing.Now.AddSeconds(-40)));

		detector.LastDrivingEvidence.Should().BeNull();
		detector.IsInVehicle.Should().BeFalse();
	}

	/// <summary>
	/// Verifies that a vehicle whose exit the platform never reported does not block the next parking forever: the report ends it.
	/// </summary>
	[Fact]
	public void Watch_VehicleExitMissedBeforeAReport_ShouldStillReportTheNextStopByStillness()
	{
		var outing = DriveWithTransition(Outing(), 120).Stand(30).Enter(MotionActivity.Walking).Walk(60, WalkingPace).Gap(700);
		outing.Drive(300, 30).Stand(600);

		var reports = Watch(outing);

		reports.Should().HaveCount(2);
	}

	/// <summary>
	/// Verifies that a cached last-known position from long before the in-vehicle transition is not the start of the trip: the trip
	/// starts at the next real fix, so a drive of 170 m is no confirmed trip.
	/// </summary>
	[Fact]
	public void Observe_CachedFixLongBeforeTheVehicleEnter_ShouldNotBecomeTheTripStart()
	{
		var detector = new ParkingDetector();
		detector.ObserveActivity(new MotionTransition(MotionActivity.InVehicle, true, Start));
		detector.Observe(new GpsFix(new GeoPoint(Latitude + 0.05, Longitude), 10, null, Start.AddMinutes(-20)));
		var outing = Outing().Drive(20, 30).Leave(MotionActivity.InVehicle).Stand(400);
		foreach (var item in outing.Events)
		{
			Feed(detector, item);
		}

		detector.GetParkedFix(outing.Now).Should().BeNull();
	}

	/// <summary>
	/// Verifies that a cached last-known position from shortly before the in-vehicle transition is the start of the trip, so a drive of
	/// 500 m is a confirmed trip.
	/// </summary>
	[Fact]
	public void Observe_CachedFixShortlyBeforeTheVehicleEnter_ShouldBeTheTripStart()
	{
		var detector = new ParkingDetector();
		detector.ObserveActivity(new MotionTransition(MotionActivity.InVehicle, true, Start));
		detector.Observe(new GpsFix(new GeoPoint(Latitude, Longitude), 10, null, Start.AddMinutes(-5)));
		var outing = Outing().Drive(60, 30).Leave(MotionActivity.InVehicle).Stand(400);
		foreach (var item in outing.Events)
		{
			Feed(detector, item);
		}

		detector.GetParkedFix(outing.Now).Should().NotBeNull();
	}
	#endregion

	#region Activity State Tests
	/// <summary>
	/// Verifies that the detector knows it is in a vehicle from the enter until the exit, whatever order they arrive in.
	/// </summary>
	[Fact]
	public void IsInVehicle_EnterAndExit_ShouldFollowTheLatestByTime()
	{
		var detector = new ParkingDetector();
		detector.IsInVehicle.Should().BeFalse();

		detector.ObserveActivity(new MotionTransition(MotionActivity.InVehicle, true, Start));
		detector.IsInVehicle.Should().BeTrue();

		detector.ObserveActivity(new MotionTransition(MotionActivity.InVehicle, false, Start.AddMinutes(5)));
		detector.IsInVehicle.Should().BeFalse();

		detector.ObserveActivity(new MotionTransition(MotionActivity.InVehicle, true, Start.AddMinutes(2)));
		detector.IsInVehicle.Should().BeFalse("the exit is later than that late enter");
	}

	/// <summary>
	/// Verifies that the last driving evidence is the latest driving fix or transition.
	/// </summary>
	[Fact]
	public void LastDrivingEvidence_DriveAndTransitions_ShouldBeTheLatestMoment()
	{
		var detector = new ParkingDetector();
		detector.LastDrivingEvidence.Should().BeNull();

		detector.ObserveActivity(new MotionTransition(MotionActivity.InVehicle, true, Start));

		detector.LastDrivingEvidence.Should().Be(Start);
	}
	#endregion

	#region Guard Tests
	/// <summary>
	/// Verifies that a missing fix is refused.
	/// </summary>
	[Fact]
	public void Observe_Null_ShouldThrow()
	{
		var act = () => new ParkingDetector().Observe(null!); // exercising the guard clause

		act.Should().Throw<ArgumentNullException>();
	}

	/// <summary>
	/// Verifies that a missing transition is refused.
	/// </summary>
	[Fact]
	public void ObserveActivity_Null_ShouldThrow()
	{
		var act = () => new ParkingDetector().ObserveActivity(null!); // exercising the guard clause

		act.Should().Throw<ArgumentNullException>();
	}
	#endregion

	#region Exposed State Tests
	/// <summary>
	/// Verifies that the exposed state follows the in-vehicle transition and the fixes, and that a driving fix is the last vehicle fix.
	/// </summary>
	[Fact]
	public void State_AfterEnterAndDriving_ShouldExposeEnterGoodFixAndVehicleFix()
	{
		var detector = new ParkingDetector();
		detector.VehicleEnteredAt.Should().BeNull();
		detector.LastGoodFix.Should().BeNull();
		detector.LastVehicleFix.Should().BeNull();
		var entered = Start.AddSeconds(1);

		detector.ObserveActivity(new MotionTransition(MotionActivity.InVehicle, true, entered));
		var first = new GpsFix(new GeoPoint(Latitude, Longitude), 8, 10, Start.AddSeconds(2));
		var second = new GpsFix(new GeoPoint(Latitude + 0.0001, Longitude), 8, 10, Start.AddSeconds(4));
		detector.Observe(first);
		detector.Observe(second);

		detector.VehicleEnteredAt.Should().Be(entered);
		detector.LastGoodFix.Should().Be(second);
		detector.LastVehicleFix.Should().Be(second);
	}

	/// <summary>
	/// Verifies that leaving the vehicle is exposed, so that a far fix after it counts as a walk, and that a report forgets it.
	/// </summary>
	[Fact]
	public void State_VehicleExit_ShouldExposeTheExitUntilAReport()
	{
		var detector = new ParkingDetector();
		var exited = Start.AddMinutes(2);
		detector.ObserveActivity(new MotionTransition(MotionActivity.InVehicle, true, Start));

		detector.ObserveActivity(new MotionTransition(MotionActivity.InVehicle, false, exited));
		var beforeReport = detector.VehicleExitedAt;
		detector.AcknowledgeParked(exited.AddMinutes(1));

		beforeReport.Should().Be(exited);
		detector.VehicleExitedAt.Should().BeNull();
	}

	/// <summary>
	/// Verifies that a fix at walking pace changes the last good fix but not the last vehicle fix.
	/// </summary>
	[Fact]
	public void State_WalkingFix_ShouldNotChangeTheVehicleFix()
	{
		var detector = new ParkingDetector();
		var walking = new GpsFix(new GeoPoint(Latitude, Longitude), 8, WalkingPace, Start);

		detector.Observe(walking);

		detector.LastGoodFix.Should().Be(walking);
		detector.LastVehicleFix.Should().BeNull();
	}

	/// <summary>
	/// Verifies that a report forgets the in-vehicle transition and the vehicle fix, and keeps the last good fix.
	/// </summary>
	[Fact]
	public void State_AfterAcknowledgeParked_ShouldForgetTheEnterAndTheVehicleFix()
	{
		var detector = new ParkingDetector();
		detector.ObserveActivity(new MotionTransition(MotionActivity.InVehicle, true, Start));
		detector.Observe(new GpsFix(new GeoPoint(Latitude, Longitude), 8, 10, Start.AddSeconds(2)));
		detector.Observe(new GpsFix(new GeoPoint(Latitude + 0.0001, Longitude), 8, 10, Start.AddSeconds(4)));

		detector.AcknowledgeParked(Start.AddSeconds(10));

		detector.VehicleEnteredAt.Should().BeNull();
		detector.LastVehicleFix.Should().BeNull();
		detector.LastGoodFix.Should().NotBeNull();
	}
	#endregion

	#region Trip Origin Tests
	/// <summary>
	/// Verifies that a new detector has no trip start and no attempt.
	/// </summary>
	[Fact]
	public void TripOrigin_NewDetector_ShouldBeNullWithoutAnAttempt()
	{
		var detector = new ParkingDetector();

		detector.TripOrigin.Should().BeNull();
		detector.HasTripAttempt.Should().BeFalse();
	}

	/// <summary>
	/// Verifies that an in-vehicle transition without a fix before it waits for a start, which is an attempt without an origin.
	/// </summary>
	[Fact]
	public void HasTripAttempt_EnterWithoutAFix_ShouldBeTrueWithoutAnOrigin()
	{
		var detector = new ParkingDetector();

		detector.ObserveActivity(new MotionTransition(MotionActivity.InVehicle, true, Start));

		detector.HasTripAttempt.Should().BeTrue();
		detector.TripOrigin.Should().BeNull();
	}

	/// <summary>
	/// Verifies that the origin is the last fix before the in-vehicle transition, the place where the user boarded.
	/// </summary>
	[Fact]
	public void TripOrigin_EnterAfterAFix_ShouldBeThatFix()
	{
		var detector = new ParkingDetector();
		var boarding = new GpsFix(new GeoPoint(Latitude, Longitude), 8, 0, Start);
		detector.Observe(boarding);

		detector.ObserveActivity(new MotionTransition(MotionActivity.InVehicle, true, Start.AddSeconds(20)));

		detector.TripOrigin.Should().Be(boarding);
		detector.HasTripAttempt.Should().BeTrue();
	}

	/// <summary>
	/// Verifies that leaving the vehicle before the trip was confirmed drops the attempt and the origin.
	/// </summary>
	[Fact]
	public void HasTripAttempt_ExitBeforeConfirmation_ShouldBeFalse()
	{
		var detector = new ParkingDetector();
		detector.Observe(new GpsFix(new GeoPoint(Latitude, Longitude), 8, 0, Start));
		detector.ObserveActivity(new MotionTransition(MotionActivity.InVehicle, true, Start.AddSeconds(20)));

		detector.ObserveActivity(new MotionTransition(MotionActivity.InVehicle, false, Start.AddSeconds(40)));

		detector.HasTripAttempt.Should().BeFalse();
		detector.TripOrigin.Should().BeNull();
	}
	#endregion
}
