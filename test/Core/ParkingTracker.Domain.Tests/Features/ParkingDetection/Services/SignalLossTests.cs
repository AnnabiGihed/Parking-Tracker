using ParkingTracker.Domain.Features.ParkingDetection.Services;
using ParkingTracker.Domain.Features.ParkingDetection.ValueObjects;
using ParkingTracker.Domain.Features.ParkingDetection.ValueObjects.Motion;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using ParkingTracker.Domain.Tests.Features.ParkingDetection.TestDoubles;
using ParkingTracker.Domain.Tests.Features.Shared.TestDoubles;

namespace ParkingTracker.Domain.Tests.Features.ParkingDetection.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="ParkingDetector.FindSignalLoss"/> (ADR-0055) with outings built by <see cref="FixSequence"/>: a drive
///              into a garage is told with the place of the last fix, however the user comes out; a tunnel, a stop on the street and a walk
///              into a building right after parking are not.
/// </summary>
public sealed class SignalLossTests
{
	#region Static Instances
	/// <summary>
	/// The moment the outings start.
	/// </summary>
	private static readonly DateTimeOffset Start = RuleBuilder.At("2026-12-21T10:00:00Z");
	#endregion

	#region Test Infrastructure
	/// <summary>
	/// Starts an outing with a drive of three minutes that an in-vehicle transition announced.
	/// </summary>
	/// <returns>The outing, still driving.</returns>
	private static FixSequence Driving()
	{
		return new FixSequence(Start, new GeoPoint(50.85, 4.35)).Stand(40).Drive(20, 30).Enter(MotionActivity.InVehicle, secondsLate: 20).Drive(160, 30);
	}

	/// <summary>
	/// Replays an outing as the watcher does, with a look every 15 seconds, up to the first parking.
	/// </summary>
	/// <param name="outing">The outing.</param>
	/// <param name="secondsAfter">How long to keep looking once the outing ended.</param>
	/// <returns>The signal loss that was known when the parking was found.</returns>
	private static GpsFix? LossAtTheParking(FixSequence outing, int secondsAfter = 30)
	{
		var detector = new ParkingDetector();
		var next = 0;
		for (var now = Start; now <= outing.Now.AddSeconds(secondsAfter); now = now.AddSeconds(15))
		{
			for (; next < outing.Events.Count && outing.Events[next].Arrival <= now; next++)
			{
				Feed(detector, outing.Events[next]);
			}

			if (detector.GetParkedFix(now) is not null)
			{
				return detector.FindSignalLoss(now);
			}
		}

		throw new InvalidOperationException("The outing found no parking.");
	}

	/// <summary>
	/// Hands a whole outing to a detector.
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
	/// Hands one event to the detector.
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
	#endregion

	#region Car Park Tests
	/// <summary>
	/// Verifies that the entrance is known when the phone reports the walk before any position came back.
	/// </summary>
	[Fact]
	public void FindSignalLoss_WalkReportedInsideTheGarage_ShouldGiveTheEntrance()
	{
		var outing = Driving();
		var entrance = outing.Position;
		outing.Gap(300).Leave(MotionActivity.InVehicle, secondsLate: 240).Enter(MotionActivity.Walking, secondsLate: 200);

		LossAtTheParking(outing)!.Point.Should().Be(entrance);
	}

	/// <summary>
	/// Verifies that the entrance stays known when the user waits at the exit, where the detector sees a stop on the street.
	/// </summary>
	[Fact]
	public void FindSignalLoss_WaitingAtTheExitOnFoot_ShouldGiveTheEntrance()
	{
		var outing = Driving();
		var entrance = outing.Position;
		outing.Gap(240).Leave(MotionActivity.InVehicle, secondsLate: 180).Walk(40, 1.4).Stand(24).Enter(MotionActivity.Walking, secondsLate: 90).Walk(60, 1.4);

		LossAtTheParking(outing)!.Point.Should().Be(entrance);
	}

	/// <summary>
	/// Verifies that the entrance stays known without activity transitions, when the user stays near the exit.
	/// </summary>
	[Fact]
	public void FindSignalLoss_NoTransitions_ShouldGiveTheEntrance()
	{
		var outing = new FixSequence(Start, new GeoPoint(50.85, 4.35)).Drive(180, 30);
		var entrance = outing.Position;
		outing.Gap(240).Walk(30, 1.4).Stand(200);

		LossAtTheParking(outing)!.Point.Should().Be(entrance);
	}

	/// <summary>
	/// Verifies that an exit reported by mistake earlier in the drive does not hide the garage.
	/// </summary>
	[Fact]
	public void FindSignalLoss_ExitReportedEarlierInTheDrive_ShouldGiveTheEntrance()
	{
		var outing = Driving().Leave(MotionActivity.InVehicle).Drive(60, 30);
		var entrance = outing.Position;
		outing.Gap(300).Enter(MotionActivity.Walking, secondsLate: 200);

		Replay(outing).FindSignalLoss(outing.Now)!.Point.Should().Be(entrance);
	}
	#endregion

	#region Street Tests
	/// <summary>
	/// Verifies that a tunnel is forgotten once the car drives on, also when a jam and a parking on the street follow.
	/// </summary>
	[Fact]
	public void FindSignalLoss_TunnelThenJamThenStreet_ShouldGiveNothing()
	{
		var outing = Driving().Gap(60).Drive(20, 30).Stand(60).Drive(20, 30).Stand(30).Leave(MotionActivity.InVehicle).Enter(MotionActivity.Walking).Walk(40, 1.4);

		LossAtTheParking(outing).Should().BeNull();
	}

	/// <summary>
	/// Verifies that a tunnel that ends in a jam is forgotten by the distance, before the car goes fast again.
	/// </summary>
	[Fact]
	public void FindSignalLoss_TunnelIntoAJam_ShouldGiveNothing()
	{
		var outing = Driving();
		var detector = Replay(outing);
		var afterTunnel = outing.Now.AddSeconds(60);
		detector.FindSignalLoss(afterTunnel).Should().NotBeNull("the car may still be in a garage");

		detector.Observe(new GpsFix(new GeoPoint(outing.Position.Latitude + 0.004, outing.Position.Longitude), 8, 0, afterTunnel));

		detector.FindSignalLoss(afterTunnel).Should().BeNull();
	}

	/// <summary>
	/// Verifies that a stop on the street followed by a building without signal is no car park.
	/// </summary>
	[Fact]
	public void FindSignalLoss_StoppedOnTheStreetThenWentInside_ShouldGiveNothing()
	{
		var outing = Driving().Stand(30).Leave(MotionActivity.InVehicle).Enter(MotionActivity.Walking).Walk(20, 1.4).Gap(300);

		LossAtTheParking(outing).Should().BeNull();
	}

	/// <summary>
	/// Verifies that a driver who walks into a building right after parking, before the position stood still, is not in a car park.
	/// </summary>
	[Fact]
	public void FindSignalLoss_WalkedWithinHalfAMinute_ShouldGiveNothing()
	{
		var outing = Driving().Gap(20).Leave(MotionActivity.InVehicle).Enter(MotionActivity.Walking).Gap(120);

		LossAtTheParking(outing).Should().BeNull();
	}

	/// <summary>
	/// Verifies that a vehicle that was left before the signal was lost is on the street.
	/// </summary>
	[Fact]
	public void FindSignalLoss_LeftTheVehicleBeforeTheLoss_ShouldGiveNothing()
	{
		var outing = Driving().Stand(10).Leave(MotionActivity.InVehicle, secondsLate: 6).Gap(120).Enter(MotionActivity.Walking);

		LossAtTheParking(outing).Should().BeNull();
	}

	/// <summary>
	/// Verifies that a pause without a confirmed trip says nothing: the phone was not in a car.
	/// </summary>
	[Fact]
	public void FindSignalLoss_NoTrip_ShouldGiveNothing()
	{
		var outing = new FixSequence(Start, new GeoPoint(50.85, 4.35)).Walk(120, 1.4).Drive(6, 20);

		Replay(outing).FindSignalLoss(outing.Now.AddMinutes(5)).Should().BeNull();
	}

	/// <summary>
	/// Verifies that the loss is forgotten with the trip once the parking is acknowledged.
	/// </summary>
	[Fact]
	public void FindSignalLoss_AfterTheReport_ShouldGiveNothing()
	{
		var outing = Driving().Gap(120).Walk(4, 1.4);
		var detector = Replay(outing);
		detector.FindSignalLoss(outing.Now).Should().NotBeNull();

		detector.AcknowledgeParked(outing.Now);

		detector.FindSignalLoss(outing.Now.AddMinutes(1)).Should().BeNull();
	}

	/// <summary>
	/// Verifies that a walk that the phone reported by mistake in a jam does not keep an old loss alive while the car drives on.
	/// </summary>
	[Fact]
	public void FindSignalLoss_WalkReportedInAJamThenDroveOn_ShouldGiveNothing()
	{
		var outing = Driving().Gap(60).Stand(20).Enter(MotionActivity.Walking);
		var detector = Replay(outing);
		detector.FindSignalLoss(outing.Now).Should().NotBeNull();

		detector = Replay(outing.Drive(120, 30));

		detector.FindSignalLoss(outing.Now).Should().BeNull();
	}

	/// <summary>
	/// Verifies that a new ride after a walk forgets the loss, before any fast fix.
	/// </summary>
	[Fact]
	public void FindSignalLoss_NewRideAfterAWalk_ShouldGiveNothing()
	{
		var outing = Driving().Gap(60).Stand(10).Enter(MotionActivity.Walking).Stand(10);
		var detector = Replay(outing);
		detector.FindSignalLoss(outing.Now).Should().NotBeNull();

		detector.ObserveActivity(new MotionTransition(MotionActivity.InVehicle, true, outing.Now));

		detector.FindSignalLoss(outing.Now).Should().BeNull();
	}

	/// <summary>
	/// Verifies that a second walk does not hide the one right after the loss.
	/// </summary>
	[Fact]
	public void FindSignalLoss_WalkedAtOnceAndAgainLater_ShouldGiveNothing()
	{
		var outing = Driving().Gap(10).Leave(MotionActivity.InVehicle).Enter(MotionActivity.Walking).Gap(60).Enter(MotionActivity.Walking).Gap(60);

		Replay(outing).FindSignalLoss(outing.Now).Should().BeNull();
	}
	#endregion
}
