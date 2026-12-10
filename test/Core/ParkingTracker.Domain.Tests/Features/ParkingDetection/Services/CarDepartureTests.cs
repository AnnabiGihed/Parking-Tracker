using ParkingTracker.Domain.Features.Cars.ValueObjects;
using ParkingTracker.Domain.Features.ParkingDetection.Services;
using ParkingTracker.Domain.Features.ParkingDetection.ValueObjects;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;

namespace ParkingTracker.Domain.Tests.Features.ParkingDetection.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="CarDeparture"/>: the user has driven away only when an in-vehicle transition came after the
///              car was saved and a fix after it is at vehicle speed or surely more than 150 m from the car.
/// </summary>
public sealed class CarDepartureTests
{
	#region Constants
	/// <summary>
	/// Degrees of latitude per metre.
	/// </summary>
	private const double DegreesPerMetre = 1 / 111_195.0;

	/// <summary>
	/// The accuracy of the fixes of the tests, in metres.
	/// </summary>
	private const double Accuracy = 10;
	#endregion

	#region Static Instances
	/// <summary>
	/// When the car was saved.
	/// </summary>
	private static readonly DateTimeOffset Saved = new(2026, 12, 10, 9, 0, 0, TimeSpan.Zero);

	/// <summary>
	/// Where the car stands.
	/// </summary>
	private static readonly GeoPoint Spot = new(50.8265, 4.3650);

	/// <summary>
	/// The saved car.
	/// </summary>
	private static readonly ParkedCar Car = new(Spot, Saved, "Paid parking", string.Empty);
	#endregion

	#region HasLeft Tests
	/// <summary>
	/// Verifies that without an in-vehicle transition the user stays, whatever the fixes say.
	/// </summary>
	[Fact]
	public void HasLeft_NoVehicleEnter_ShouldStay()
	{
		var far = FixAt(500, Saved.AddMinutes(5), 10);

		CarDeparture.HasLeft(Car, null, null, far, far).Should().BeFalse();
	}

	/// <summary>
	/// Verifies that a transition from before the car was saved belongs to the drive that ended at the car.
	/// </summary>
	[Fact]
	public void HasLeft_VehicleEnterBeforeTheCar_ShouldStay()
	{
		var far = FixAt(500, Saved.AddMinutes(5), 10);

		CarDeparture.HasLeft(Car, Saved.AddMinutes(-3), null, far, far).Should().BeFalse();
	}

	/// <summary>
	/// Verifies that a phone in a vehicle that is only 100 m from the car at walking pace has not left.
	/// </summary>
	[Fact]
	public void HasLeft_FixOneHundredMetresAwayAtWalkingPace_ShouldStay()
	{
		var near = FixAt(100, Saved.AddMinutes(6), 1.2);

		CarDeparture.HasLeft(Car, Saved.AddMinutes(5), null, near, null).Should().BeFalse();
	}

	/// <summary>
	/// Verifies that a fix beyond 150 m, with its accuracy deducted, ends the stay.
	/// </summary>
	[Fact]
	public void HasLeft_FixBeyondTheDepartureDistance_ShouldLeave()
	{
		var far = FixAt(CarDeparture.DepartureDistance + Accuracy + 20, Saved.AddMinutes(6), 1.2);

		CarDeparture.HasLeft(Car, Saved.AddMinutes(5), null, far, null).Should().BeTrue();
	}

	/// <summary>
	/// Verifies that the accuracy counts against the fix: 160 m away with an accuracy of 10 m is not surely beyond 150 m.
	/// </summary>
	[Fact]
	public void HasLeft_FixBeyondOnlyBeforeTheAccuracyIsDeducted_ShouldStay()
	{
		var uncertain = FixAt(CarDeparture.DepartureDistance + 5, Saved.AddMinutes(6), 1.2);

		CarDeparture.HasLeft(Car, Saved.AddMinutes(5), null, uncertain, null).Should().BeFalse();
	}

	/// <summary>
	/// Verifies that a fix at vehicle speed after the transition ends the stay even next to the car.
	/// </summary>
	[Fact]
	public void HasLeft_VehicleSpeedFixNearTheCar_ShouldLeave()
	{
		var fast = FixAt(20, Saved.AddMinutes(6), 8);

		CarDeparture.HasLeft(Car, Saved.AddMinutes(5), null, fast, fast).Should().BeTrue();
	}

	/// <summary>
	/// Verifies that a vehicle-speed fix from before the transition, for example the drive that ended at the car, does not count.
	/// </summary>
	[Fact]
	public void HasLeft_VehicleSpeedFixOlderThanTheEnter_ShouldStay()
	{
		var older = FixAt(20, Saved.AddMinutes(4), 8);
		var near = FixAt(20, Saved.AddMinutes(6), 1);

		CarDeparture.HasLeft(Car, Saved.AddMinutes(5), null, near, older).Should().BeFalse();
	}

	/// <summary>
	/// Verifies that a far fix from before the transition does not count either.
	/// </summary>
	[Fact]
	public void HasLeft_FarFixOlderThanTheEnter_ShouldStay()
	{
		var older = FixAt(500, Saved.AddMinutes(4), 1);

		CarDeparture.HasLeft(Car, Saved.AddMinutes(5), null, older, null).Should().BeFalse();
	}

	/// <summary>
	/// Verifies that a far fix taken after the vehicle was left again is a walk, not a drive: a wrong in-vehicle transition followed
	/// by a walk of a few hundred metres keeps the car.
	/// </summary>
	[Fact]
	public void HasLeft_FarFixAfterTheVehicleExit_ShouldStay()
	{
		var walkedAway = FixAt(500, Saved.AddMinutes(15), 1.2);

		CarDeparture.HasLeft(Car, Saved.AddMinutes(5), Saved.AddMinutes(6), walkedAway, null).Should().BeFalse();
	}

	/// <summary>
	/// Verifies that a far fix taken before the vehicle was left still ends the stay.
	/// </summary>
	[Fact]
	public void HasLeft_FarFixBeforeTheVehicleExit_ShouldLeave()
	{
		var far = FixAt(500, Saved.AddMinutes(8), 10);

		CarDeparture.HasLeft(Car, Saved.AddMinutes(5), Saved.AddMinutes(9), far, null).Should().BeTrue();
	}

	/// <summary>
	/// Verifies that a missing car is rejected.
	/// </summary>
	[Fact]
	public void HasLeft_NoCar_ShouldThrow()
	{
		var act = () => CarDeparture.HasLeft(null!, Saved, null, null, null);

		act.Should().Throw<ArgumentNullException>();
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Builds a fix north of the car.
	/// </summary>
	/// <param name="metres">How far from the car.</param>
	/// <param name="time">When the fix was taken.</param>
	/// <param name="speed">The speed of the device in metres per second.</param>
	/// <returns>The fix.</returns>
	private static GpsFix FixAt(double metres, DateTimeOffset time, double speed)
	{
		return new GpsFix(new GeoPoint(Spot.Latitude + (metres * DegreesPerMetre), Spot.Longitude), Accuracy, speed, time);
	}
	#endregion
}
