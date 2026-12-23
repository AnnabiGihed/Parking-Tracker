using ParkingTracker.Domain.Features.ParkingDetection.Services;
using ParkingTracker.Domain.Features.ParkingDetection.ValueObjects;
using ParkingTracker.Domain.Features.Shared.Services.Geo;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using ParkingTracker.Domain.Tests.Features.Shared.TestDoubles;

namespace ParkingTracker.Domain.Tests.Features.ParkingDetection.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="StopPositionEstimator"/>: the slow fixes after the stop are combined into a weighted median
///              that a scatter or an outlier barely moves, and the detected fix is kept when there are too few fixes or they describe
///              another place.
/// </summary>
public sealed class StopPositionEstimatorTests
{
	#region Constants
	/// <summary>
	/// Degrees of latitude per metre, on the sphere that <c>GeoMath</c> uses.
	/// </summary>
	private const double DegreesPerMetre = 1 / 111_195.0;
	#endregion

	#region Static Instances
	/// <summary>
	/// The moment the car stopped.
	/// </summary>
	private static readonly DateTimeOffset Stopped = RuleBuilder.At("2026-11-16T10:00:00Z");

	/// <summary>
	/// Where the car really stands.
	/// </summary>
	private static readonly GeoPoint Truth = new(50.85, 4.35);
	#endregion

	#region Estimate Tests
	/// <summary>
	/// Verifies that fixes scattered around the truth give a point closer to it than the detected fix, keeping its speed and time.
	/// </summary>
	[Fact]
	public void Estimate_ScatteredFixes_ShouldBeCloserToTheTruth()
	{
		var detected = Fix(0, north: 9, speed: 8);
		var history = new[] { detected, Fix(2, north: -3), Fix(4, north: 2), Fix(6, north: 0), Fix(8, north: 1), Fix(10, north: -1) };

		var estimate = StopPositionEstimator.Estimate(history, detected, Stopped, null);

		GeoMath.Distance(estimate.Point, Truth).Should().BeLessThan(0.5);
		estimate.Time.Should().Be(detected.Time);
		estimate.SpeedMetresPerSecond.Should().Be(detected.SpeedMetresPerSecond);
	}

	/// <summary>
	/// Verifies that one fix far off the others, within the radius of the stop, has little effect.
	/// </summary>
	[Fact]
	public void Estimate_Outlier_ShouldHaveLittleEffect()
	{
		var detected = Fix(0, north: 0);
		var history = new[] { Fix(2, north: 0), Fix(4, north: 1), Fix(6, north: 13), Fix(8, north: -1), Fix(10, north: 0) };

		var estimate = StopPositionEstimator.Estimate(history, detected, Stopped, null);

		GeoMath.Distance(estimate.Point, Truth).Should().BeLessThan(0.5);
	}

	/// <summary>
	/// Verifies that with fewer than three fixes the detected fix is returned unchanged.
	/// </summary>
	[Fact]
	public void Estimate_TwoFixes_ShouldReturnTheDetectedFix()
	{
		var detected = Fix(0, north: 5);

		var estimate = StopPositionEstimator.Estimate([Fix(2, north: 0), Fix(4, north: 0)], detected, Stopped, null);

		estimate.Should().BeSameAs(detected);
	}

	/// <summary>
	/// Verifies that fixes at 1 m/s or faster are not used, and a fix without a speed is.
	/// </summary>
	[Fact]
	public void Estimate_FasterFixes_ShouldBeIgnored()
	{
		var detected = Fix(0, north: 0);
		var history = new[] { Fix(2, north: 8, speed: 1), Fix(4, north: 8, speed: 2), Fix(6, north: 0), Fix(8, north: 0, speed: null), Fix(10, north: 0, speed: 0.5) };

		var estimate = StopPositionEstimator.Estimate(history, detected, Stopped, null);

		estimate.Point.Should().Be(Truth);
	}

	/// <summary>
	/// Verifies that fixes from the moment the user walks are not used.
	/// </summary>
	[Fact]
	public void Estimate_WalkingAway_ShouldIgnoreTheFixesOfTheWalk()
	{
		var detected = Fix(0, north: 0);
		var history = new[] { Fix(2, north: 1), Fix(4, north: 1), Fix(6, north: 10), Fix(8, north: 10), Fix(10, north: 10) };

		var estimate = StopPositionEstimator.Estimate(history, detected, Stopped, Stopped.AddSeconds(6));

		estimate.Should().BeSameAs(detected);
	}

	/// <summary>
	/// Verifies that a walk that began before the stop does not end the search for fixes.
	/// </summary>
	[Fact]
	public void Estimate_WalkBeforeTheStart_ShouldBeIgnored()
	{
		var detected = Fix(0, north: 4);

		var estimate = StopPositionEstimator.Estimate([Fix(2, north: 0), Fix(4, north: 0), Fix(6, north: 0)], detected, Stopped, Stopped.AddSeconds(-30));

		estimate.Point.Should().Be(Truth);
	}

	/// <summary>
	/// Verifies that fixes more than 60 seconds after the first of the rest are not used.
	/// </summary>
	[Fact]
	public void Estimate_LaterThanSixtySeconds_ShouldNotBeUsed()
	{
		var detected = Fix(0, north: 0);
		var history = new[] { Fix(2, north: 0), Fix(30, north: 0), Fix(63, north: 10), Fix(65, north: 10), Fix(67, north: 10) };

		var estimate = StopPositionEstimator.Estimate(history, detected, Stopped, null);

		estimate.Should().BeSameAs(detected);
	}

	/// <summary>
	/// Verifies that no fix is used from the first one more than 15 metres from the first slow fix.
	/// </summary>
	[Fact]
	public void Estimate_LeftTheStop_ShouldIgnoreLaterFixes()
	{
		var detected = Fix(0, north: 0);
		var history = new[] { Fix(2, north: 0), Fix(4, north: 0), Fix(6, north: 20), Fix(8, north: 0), Fix(10, north: 0) };

		var estimate = StopPositionEstimator.Estimate(history, detected, Stopped, null);

		estimate.Should().BeSameAs(detected);
	}

	/// <summary>
	/// Verifies that a car that waited, then crept into its space before the user walked away, is placed in that space.
	/// </summary>
	[Fact]
	public void Estimate_CreptToTheSpaceBeforeWalking_ShouldUseTheLastRest()
	{
		var estimate = StopPositionEstimator.Estimate(WaitThenMove(), Fix(0, north: -10), Stopped, Stopped.AddSeconds(100));

		estimate.Point.Should().Be(Truth);
	}

	/// <summary>
	/// Verifies that a last rest with fewer than three fixes is skipped for the one before it.
	/// </summary>
	[Fact]
	public void Estimate_LastRestTooShort_ShouldUseTheRestBeforeIt()
	{
		var estimate = StopPositionEstimator.Estimate(WaitThenMove(), Fix(0, north: -10), Stopped, Stopped.AddSeconds(94));

		GeoMath.Distance(estimate.Point, Truth).Should().BeApproximately(10, 0.1);
	}

	/// <summary>
	/// Verifies that without a known start of walking the first rest counts, because the later one may be the user at a door.
	/// </summary>
	[Fact]
	public void Estimate_MovedWithoutAKnownWalk_ShouldUseTheFirstRest()
	{
		var estimate = StopPositionEstimator.Estimate(WaitThenMove(), Fix(0, north: -10), Stopped, null);

		GeoMath.Distance(estimate.Point, Truth).Should().BeApproximately(10, 0.1);
	}

	/// <summary>
	/// Verifies that an estimate more than 15 metres from the detected position is not taken.
	/// </summary>
	[Fact]
	public void Estimate_TooFarFromTheDetectedFix_ShouldReturnTheDetectedFix()
	{
		var detected = Fix(0, north: 16);

		var estimate = StopPositionEstimator.Estimate([Fix(2, north: 0), Fix(4, north: 0), Fix(6, north: 0)], detected, Stopped, null);

		estimate.Should().BeSameAs(detected);
	}

	/// <summary>
	/// Verifies that the accuracy of the estimate is the median accuracy of the fixes used, not better for having several.
	/// </summary>
	[Fact]
	public void Estimate_Accuracy_ShouldBeTheMedianOfTheFixesUsed()
	{
		var detected = Fix(0, north: 0, accuracy: 3);

		var estimate = StopPositionEstimator.Estimate([Fix(2, north: 0, accuracy: 6), Fix(4, north: 0, accuracy: 20), Fix(6, north: 0, accuracy: 10), Fix(8, north: 0, accuracy: 0)], detected, Stopped, null);

		estimate.AccuracyMetres.Should().Be(8);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Builds the fixes of a rest of more than a minute 10 metres south of the truth, a slow move, and a rest at the truth.
	/// </summary>
	/// <returns>The fixes, oldest first.</returns>
	private static GpsFix[] WaitThenMove()
	{
		return
		[
			Fix(2, north: -10), Fix(30, north: -10), Fix(60, north: -10), Fix(80, north: -10),
			Fix(84, north: -5, speed: 1.5),
			Fix(88, north: 0), Fix(92, north: 0), Fix(96, north: 0),
		];
	}

	/// <summary>
	/// Builds a fix north of the truth, a while after the stop.
	/// </summary>
	/// <param name="seconds">How long after the stop.</param>
	/// <param name="north">The metres north of the truth.</param>
	/// <param name="speed">The speed reported by the device.</param>
	/// <param name="accuracy">The accuracy in metres.</param>
	/// <returns>The fix.</returns>
	private static GpsFix Fix(int seconds, double north, double? speed = 0, double accuracy = 8)
	{
		return new GpsFix(new GeoPoint(Truth.Latitude + (north * DegreesPerMetre), Truth.Longitude), accuracy, speed, Stopped.AddSeconds(seconds));
	}
	#endregion
}
