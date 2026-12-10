using ParkingTracker.Application.Features.ParkingDetection.Services;
using ParkingTracker.Domain.Features.ParkingDetection.ValueObjects;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;

namespace ParkingTracker.Application.Tests.Features.ParkingDetection.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : Unit tests for <see cref="ParkingModeRule"/>: the position is followed closely in a vehicle, for ten minutes after the
///              last driving evidence or a wake-up, and not for a phone stuck in the "in a vehicle" state; two low-power fixes wake the
///              service only when they show movement beyond their own accuracy.
/// </summary>
public sealed class ParkingModeRuleTests
{
	#region Static Instances
	/// <summary>
	/// The moment of the tests.
	/// </summary>
	private static readonly DateTimeOffset Now = new(2026, 11, 17, 10, 0, 0, TimeSpan.Zero);
	#endregion

	#region Decide Tests
	/// <summary>
	/// Verifies that nothing known means idle.
	/// </summary>
	[Fact]
	public void Decide_NothingKnown_ShouldBeIdle()
	{
		ParkingModeRule.Decide(isInVehicle: false, lastDrivingEvidence: null, activeSince: null, Now).Should().Be(ParkingTrackingMode.Idle);
	}

	/// <summary>
	/// Verifies that a phone in a vehicle is followed closely, however long the stop in the jam lasts, up to the stuck limit.
	/// </summary>
	/// <param name="minutesSinceEvidence">How long ago the last driving evidence was.</param>
	/// <param name="expected">The mode.</param>
	[Theory]
	[InlineData(1, ParkingTrackingMode.Active)]
	[InlineData(25, ParkingTrackingMode.Active)]
	[InlineData(30, ParkingTrackingMode.Idle)]
	public void Decide_InVehicle_ShouldBeActiveUntilTheStuckLimit(int minutesSinceEvidence, ParkingTrackingMode expected)
	{
		var evidence = Now.AddMinutes(-minutesSinceEvidence);

		ParkingModeRule.Decide(isInVehicle: true, evidence, activeSince: null, Now).Should().Be(expected);
	}

	/// <summary>
	/// Verifies that after the vehicle was left the position is followed for ten minutes more.
	/// </summary>
	/// <param name="minutesSinceEvidence">How long ago the last driving evidence was.</param>
	/// <param name="expected">The mode.</param>
	[Theory]
	[InlineData(1, ParkingTrackingMode.Active)]
	[InlineData(9, ParkingTrackingMode.Active)]
	[InlineData(10, ParkingTrackingMode.Idle)]
	public void Decide_AfterDriving_ShouldBeActiveForTenMinutes(int minutesSinceEvidence, ParkingTrackingMode expected)
	{
		var evidence = Now.AddMinutes(-minutesSinceEvidence);

		ParkingModeRule.Decide(isInVehicle: false, evidence, activeSince: null, Now).Should().Be(expected);
	}

	/// <summary>
	/// Verifies that a wake-up of the low-power fallback is active for ten minutes, and that the later of wake-up and evidence counts.
	/// </summary>
	[Fact]
	public void Decide_WakeUp_ShouldBeActiveForTenMinutesFromTheLaterMoment()
	{
		ParkingModeRule.Decide(false, null, Now.AddMinutes(-5), Now).Should().Be(ParkingTrackingMode.Active);
		ParkingModeRule.Decide(false, null, Now.AddMinutes(-11), Now).Should().Be(ParkingTrackingMode.Idle);
		ParkingModeRule.Decide(false, Now.AddMinutes(-12), Now.AddMinutes(-2), Now).Should().Be(ParkingTrackingMode.Active);
		ParkingModeRule.Decide(false, Now.AddMinutes(-2), Now.AddMinutes(-12), Now).Should().Be(ParkingTrackingMode.Active);
	}
	#endregion

	#region Wake-Up Tests
	/// <summary>
	/// Verifies that two low-power fixes wake the service only when their distance minus both accuracies is 250 m or more within
	/// three minutes.
	/// </summary>
	/// <param name="metres">The distance between the fixes.</param>
	/// <param name="accuracy">The accuracy of each fix.</param>
	/// <param name="seconds">The time between the fixes.</param>
	/// <param name="expected">Whether the fixes show movement.</param>
	[Theory]
	[InlineData(500, 50, 120, true)]
	[InlineData(360, 50, 120, true)]
	[InlineData(300, 50, 120, false)]
	[InlineData(900, 50, 200, false)]
	[InlineData(500, 50, 0, false)]
	public void IsWakeUpMovement_Fixes_ShouldNeedRealMovement(double metres, double accuracy, int seconds, bool expected)
	{
		var earlier = new GpsFix(new GeoPoint(50.85, 4.35), accuracy, null, Now);
		var later = new GpsFix(new GeoPoint(50.85 + (metres / 111_195.0), 4.35), accuracy, null, Now.AddSeconds(seconds));

		ParkingModeRule.IsWakeUpMovement(earlier, later).Should().Be(expected);
	}

	/// <summary>
	/// Verifies the case of the emulator run: while driving at 12 m/s the low-power fixes come about every 10 seconds and 120 m apart, so
	/// no neighbours show 250 m, but the newest fix against the window of the last three minutes does.
	/// </summary>
	[Fact]
	public void IsWakeUpMovement_DrivingWithFixesEveryTenSeconds_ShouldWakeAgainstTheWindowNotTheNeighbour()
	{
		var fixes = Enumerable.Range(0, 6)
			.Select(step => new GpsFix(new GeoPoint(50.85 + (step * 120 / 111_195.0), 4.35), 8, null, Now.AddSeconds(step * 10)))
			.ToList();

		ParkingModeRule.IsWakeUpMovement(fixes[0], fixes[1]).Should().BeFalse();
		ParkingModeRule.IsWakeUpMovement(fixes[4], fixes[5]).Should().BeFalse();
		ParkingModeRule.IsWakeUpMovement(fixes.Take(2), fixes[2]).Should().BeFalse();
		ParkingModeRule.IsWakeUpMovement(fixes.Take(5), fixes[5]).Should().BeTrue();
	}

	/// <summary>
	/// Verifies that a phone that sits with jittering fixes for an hour never wakes the session against the window.
	/// </summary>
	[Fact]
	public void IsWakeUpMovement_SittingWithJitter_ShouldNeverWake()
	{
		var random = new Random(7);
		var window = new List<GpsFix>();
		for (var step = 0; step < 360; step++)
		{
			var jitter = (random.NextDouble() - 0.5) * 120 / 111_195.0;
			var fix = new GpsFix(new GeoPoint(50.85 + jitter, 4.35 + jitter), 10, null, Now.AddSeconds(step * 10));
			window.RemoveAll(old => fix.Time - old.Time > ParkingModeRule.WakeUpWindow);

			ParkingModeRule.IsWakeUpMovement(window, fix).Should().BeFalse();
			window.Add(fix);
		}
	}
	#endregion
}
