using ParkingTracker.Domain.Features.ParkingDetection.Services;
using ParkingTracker.Domain.Features.ParkingDetection.ValueObjects;

namespace ParkingTracker.Domain.Tests.Features.ParkingDetection.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="MobilityStateRule"/>: every row of the table of the T9 design, in the order in which the first
///              match wins, and the transitions between states as the facts change through a car trip and through a bus ride.
/// </summary>
public sealed class MobilityStateRuleTests
{
	#region Static Instances
	/// <summary>
	/// Facts with evidence and nothing else.
	/// </summary>
	private static readonly MobilityFacts Evidence = new(true, false, false, false, false, VehicleKind.Unknown);
	#endregion

	#region Decide Tests
	/// <summary>
	/// Verifies that nothing seen and no saved car is unknown, whatever else the facts say.
	/// </summary>
	[Fact]
	public void Decide_NoEvidenceNoCar_ShouldBeUnknown()
	{
		var facts = new MobilityFacts(false, false, false, false, false, VehicleKind.Unknown);

		MobilityStateRule.Decide(facts).Should().Be(MobilityState.Unknown);
	}

	/// <summary>
	/// Verifies that a saved car is a parked state even before a fix or a transition arrived: the car was read at the start.
	/// </summary>
	[Fact]
	public void Decide_NoEvidenceButASavedCar_ShouldBeParked()
	{
		var facts = new MobilityFacts(false, true, false, false, false, VehicleKind.Unknown);

		MobilityStateRule.Decide(facts).Should().Be(MobilityState.Parked);
	}

	/// <summary>
	/// Verifies that evidence without a car, a vehicle or a trip is walking.
	/// </summary>
	[Fact]
	public void Decide_EvidenceOnly_ShouldBeWalking()
	{
		MobilityStateRule.Decide(Evidence).Should().Be(MobilityState.Walking);
	}

	/// <summary>
	/// Verifies that an in-vehicle transition, or an attempted trip, is a trip that may be starting, with or without a saved car.
	/// </summary>
	/// <param name="isInVehicle">Whether the phone is in a vehicle.</param>
	/// <param name="hasTripAttempt">Whether a trip is attempted.</param>
	/// <param name="hasSavedCar">Whether a car is saved.</param>
	[Theory]
	[InlineData(true, false, false)]
	[InlineData(false, true, false)]
	[InlineData(true, true, true)]
	[InlineData(false, true, true)]
	public void Decide_VehicleOrAttemptWithoutConfirmation_ShouldBeStarting(bool isInVehicle, bool hasTripAttempt, bool hasSavedCar)
	{
		var facts = Evidence with { IsInVehicle = isInVehicle, HasTripAttempt = hasTripAttempt, HasSavedCar = hasSavedCar };

		MobilityStateRule.Decide(facts).Should().Be(MobilityState.Starting);
	}

	/// <summary>
	/// Verifies that a confirmed trip is driving when the vehicle is the car or not known.
	/// </summary>
	/// <param name="kind">The kind of the vehicle.</param>
	[Theory]
	[InlineData(VehicleKind.Car)]
	[InlineData(VehicleKind.Unknown)]
	public void Decide_ConfirmedTripInTheCarOrUnknown_ShouldBeDriving(VehicleKind kind)
	{
		var facts = Evidence with { IsTripConfirmed = true, IsInVehicle = true, Kind = kind };

		MobilityStateRule.Decide(facts).Should().Be(MobilityState.Driving);
	}

	/// <summary>
	/// Verifies that a confirmed trip in another vehicle is riding, also while the car stays saved.
	/// </summary>
	/// <param name="hasSavedCar">Whether the car is saved.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void Decide_ConfirmedTripInAnotherVehicle_ShouldBeRiding(bool hasSavedCar)
	{
		var facts = Evidence with { IsTripConfirmed = true, IsInVehicle = true, HasSavedCar = hasSavedCar, Kind = VehicleKind.Other };

		MobilityStateRule.Decide(facts).Should().Be(MobilityState.Riding);
	}

	/// <summary>
	/// Verifies that another vehicle that is not confirmed yet is only starting: a bus is told apart on a confirmed trip.
	/// </summary>
	[Fact]
	public void Decide_UnconfirmedTripInAnotherVehicle_ShouldBeStarting()
	{
		var facts = Evidence with { IsInVehicle = true, Kind = VehicleKind.Other };

		MobilityStateRule.Decide(facts).Should().Be(MobilityState.Starting);
	}

	/// <summary>
	/// Verifies that a saved car with no trip is parked.
	/// </summary>
	[Fact]
	public void Decide_SavedCarAndNoTrip_ShouldBeParked()
	{
		MobilityStateRule.Decide(Evidence with { HasSavedCar = true }).Should().Be(MobilityState.Parked);
	}

	/// <summary>
	/// Verifies that the first matching row wins: a confirmed trip beats a saved car and an in-vehicle transition.
	/// </summary>
	[Fact]
	public void Decide_ConfirmedTripWithSavedCarAndVehicle_ShouldBeDrivingNotStartingOrParked()
	{
		var facts = new MobilityFacts(true, true, true, true, true, VehicleKind.Car);

		MobilityStateRule.Decide(facts).Should().Be(MobilityState.Driving);
	}
	#endregion

	#region Transition Tests
	/// <summary>
	/// Verifies the states of a car trip from the saved car to the next parking, as the facts change one after the other.
	/// </summary>
	[Fact]
	public void Decide_CarTrip_ShouldGoParkedStartingDrivingThenWalkingWhenTheCarIsGone()
	{
		var parked = new MobilityFacts(true, true, false, false, false, VehicleKind.Unknown);
		var boarding = parked with { IsInVehicle = true, HasTripAttempt = true, Kind = VehicleKind.Car };
		var driving = boarding with { IsTripConfirmed = true };
		var carCleared = new MobilityFacts(true, false, false, false, false, VehicleKind.Unknown);

		new[] { parked, boarding, driving, carCleared }.Select(MobilityStateRule.Decide).Should().Equal(
			MobilityState.Parked,
			MobilityState.Starting,
			MobilityState.Driving,
			MobilityState.Walking);
	}

	/// <summary>
	/// Verifies the states of a bus ride with the car parked far away: starting, riding, and parked again at the stop.
	/// </summary>
	[Fact]
	public void Decide_BusRideWithTheCarParkedFar_ShouldGoStartingRidingParked()
	{
		var boarding = new MobilityFacts(true, true, false, true, true, VehicleKind.Other);
		var riding = boarding with { IsTripConfirmed = true };
		var stopped = new MobilityFacts(true, true, false, false, false, VehicleKind.Unknown);

		new[] { boarding, riding, stopped }.Select(MobilityStateRule.Decide).Should().Equal(
			MobilityState.Starting,
			MobilityState.Riding,
			MobilityState.Parked);
	}

	/// <summary>
	/// Verifies that a drive whose vehicle turns out to be another one moves from driving to riding.
	/// </summary>
	[Fact]
	public void Decide_KindBecomesOtherDuringTheTrip_ShouldMoveFromDrivingToRiding()
	{
		var driving = new MobilityFacts(true, false, true, true, true, VehicleKind.Unknown);
		var riding = driving with { Kind = VehicleKind.Other };

		MobilityStateRule.Decide(driving).Should().Be(MobilityState.Driving);
		MobilityStateRule.Decide(riding).Should().Be(MobilityState.Riding);
	}
	#endregion
}
