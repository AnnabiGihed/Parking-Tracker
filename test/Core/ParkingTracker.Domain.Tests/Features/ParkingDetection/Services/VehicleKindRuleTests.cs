using ParkingTracker.Domain.Features.Cars.ValueObjects;
using ParkingTracker.Domain.Features.ParkingDetection.Services;
using ParkingTracker.Domain.Features.ParkingDetection.ValueObjects;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;

namespace ParkingTracker.Domain.Tests.Features.ParkingDetection.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="VehicleKindRule"/>: a trip that began within 150 m of the saved car, less the accuracy of the
///              origin, is the car; one that began further away is another vehicle; without a saved car, an origin before the
///              in-vehicle transition or a car that predates it, the kind stays unknown.
/// </summary>
public sealed class VehicleKindRuleTests
{
	#region Constants
	/// <summary>
	/// Degrees of latitude per metre.
	/// </summary>
	private const double DegreesPerMetre = 1 / 111_195.0;

	/// <summary>
	/// The accuracy of the origin of the tests, in metres.
	/// </summary>
	private const double Accuracy = 10;
	#endregion

	#region Static Instances
	/// <summary>
	/// When the car was saved.
	/// </summary>
	private static readonly DateTimeOffset Saved = new(2026, 12, 10, 9, 0, 0, TimeSpan.Zero);

	/// <summary>
	/// When the in-vehicle transition was entered.
	/// </summary>
	private static readonly DateTimeOffset Entered = Saved.AddHours(3);

	/// <summary>
	/// Where the car stands.
	/// </summary>
	private static readonly GeoPoint Spot = new(50.8265, 4.3650);

	/// <summary>
	/// The saved car.
	/// </summary>
	private static readonly ParkedCar Car = new(Spot, Saved, "Paid parking", string.Empty);
	#endregion

	#region Classify Tests
	/// <summary>
	/// Verifies that an origin at the car is the car.
	/// </summary>
	[Fact]
	public void Classify_OriginAtTheCar_ShouldBeCar()
	{
		VehicleKindRule.Classify(Car, OriginAt(5, Entered.AddSeconds(-30)), Entered).Should().Be(VehicleKind.Car);
	}

	/// <summary>
	/// Verifies that an origin far from the car, as at a bus stop, is another vehicle.
	/// </summary>
	[Fact]
	public void Classify_OriginFarFromTheCar_ShouldBeOther()
	{
		VehicleKindRule.Classify(Car, OriginAt(800, Entered.AddSeconds(-30)), Entered).Should().Be(VehicleKind.Other);
	}

	/// <summary>
	/// Verifies the edge of the radius: the accuracy of the origin is deducted, and exactly the radius still counts as the car.
	/// </summary>
	/// <param name="metres">The distance of the origin from the car.</param>
	/// <param name="expected">The kind that the rule gives.</param>
	[Theory]
	[InlineData(155, VehicleKind.Car)]
	[InlineData(159, VehicleKind.Car)]
	[InlineData(165, VehicleKind.Other)]
	[InlineData(400, VehicleKind.Other)]
	public void Classify_AroundTheRadius_ShouldDeductTheAccuracy(double metres, VehicleKind expected)
	{
		VehicleKindRule.Classify(Car, OriginAt(metres, Entered.AddSeconds(-30)), Entered).Should().Be(expected);
	}

	/// <summary>
	/// Verifies that without a saved car nothing can be told.
	/// </summary>
	[Fact]
	public void Classify_NoSavedCar_ShouldBeUnknown()
	{
		VehicleKindRule.Classify(null, OriginAt(800, Entered.AddSeconds(-30)), Entered).Should().Be(VehicleKind.Unknown);
	}

	/// <summary>
	/// Verifies that a trip without a start, or without an in-vehicle transition, stays unknown.
	/// </summary>
	[Fact]
	public void Classify_NoOriginOrNoTransition_ShouldBeUnknown()
	{
		VehicleKindRule.Classify(Car, null, Entered).Should().Be(VehicleKind.Unknown);
		VehicleKindRule.Classify(Car, OriginAt(800, Entered.AddSeconds(-30)), null).Should().Be(VehicleKind.Unknown);
	}

	/// <summary>
	/// Verifies that an origin fixed after the transition, where the vehicle already was, says nothing about where it was boarded.
	/// </summary>
	[Fact]
	public void Classify_OriginAfterTheTransition_ShouldBeUnknown()
	{
		VehicleKindRule.Classify(Car, OriginAt(800, Entered.AddSeconds(20)), Entered).Should().Be(VehicleKind.Unknown);
	}

	/// <summary>
	/// Verifies that a car saved after the transition, for example by the user during the trip, is not the car of this trip.
	/// </summary>
	[Fact]
	public void Classify_CarSavedAfterTheTransition_ShouldBeUnknown()
	{
		var later = Car with { Time = Entered.AddMinutes(5) };

		VehicleKindRule.Classify(later, OriginAt(800, Entered.AddSeconds(-30)), Entered).Should().Be(VehicleKind.Unknown);
	}
	#endregion

	#region Car Park Tests
	/// <summary>
	/// Verifies that a car in a car park is recognised from an exit on another side of the block, but not from anywhere.
	/// </summary>
	/// <param name="metres">How far from the saved place the trip began.</param>
	/// <param name="expected">The kind.</param>
	[Theory]
	[InlineData(300, VehicleKind.Car)]
	[InlineData(320, VehicleKind.Other)]
	public void Classify_CarInACarPark_ShouldReachFarther(double metres, VehicleKind expected)
	{
		VehicleKindRule.Classify(Car with { PlaceKind = ParkingPlaceKind.CarParkGuessed }, OriginAt(metres, Entered.AddSeconds(-30)), Entered).Should().Be(expected);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Builds an origin fix north of the car.
	/// </summary>
	/// <param name="metres">The distance from the car.</param>
	/// <param name="time">When the fix was taken.</param>
	/// <returns>The fix.</returns>
	private static GpsFix OriginAt(double metres, DateTimeOffset time)
	{
		return new GpsFix(new GeoPoint(Spot.Latitude + (metres * DegreesPerMetre), Spot.Longitude), Accuracy, 0, time);
	}
	#endregion
}
