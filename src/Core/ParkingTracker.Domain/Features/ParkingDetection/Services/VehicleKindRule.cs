using ParkingTracker.Domain.Features.Cars.ValueObjects;
using ParkingTracker.Domain.Features.ParkingDetection.ValueObjects;
using ParkingTracker.Domain.Features.Shared.Services.Geo;

namespace ParkingTracker.Domain.Features.ParkingDetection.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Tells the car of the user from another vehicle by where the trip began (ADR-0046, superseding the passenger limit of
///              ADR-0033 in part): a driver gets in at the saved car, a passenger boards where the car is not. It decides only with a
///              saved car that predates the in-vehicle transition and an origin fix taken before it; a late origin is where the vehicle
///              already was, so it says nothing. Anything else is <see cref="VehicleKind.Unknown"/>, which the callers treat as the car.
///              Pure and without state.
/// </summary>
public static class VehicleKindRule
{
	#region Constants
	/// <summary>
	/// Distance in metres from the saved car, less the accuracy of the origin, up to which the trip began at the car. It matches
	/// <see cref="CarDeparture.DepartureDistance"/>: more than the scatter of a fix and than a walk to a nearby shop.
	/// </summary>
	public const double CarOriginRadius = 150;

	/// <summary>
	/// The same distance for a car in a car park (ADR-0055). The car is saved at the entrance where the signal was lost, and the trip begins
	/// where the signal returns, which can be an exit on another side of the block.
	/// </summary>
	public const double CarParkOriginRadius = 300;
	#endregion

	#region Public Methods
	/// <summary>
	/// Classifies the vehicle of a trip.
	/// </summary>
	/// <param name="car">The saved car, or <see langword="null"/> when none is saved.</param>
	/// <param name="origin">Where the trip began, or <see langword="null"/> when it has no start yet.</param>
	/// <param name="enteredAt">When the in-vehicle transition was entered, or <see langword="null"/> when none was.</param>
	/// <returns>The kind, or <see cref="VehicleKind.Unknown"/> when the facts do not decide.</returns>
	public static VehicleKind Classify(ParkedCar? car, GpsFix? origin, DateTimeOffset? enteredAt)
	{
		if (car is null || origin is null || enteredAt is not { } entered || origin.Time > entered || car.Time > entered)
		{
			return VehicleKind.Unknown;
		}

		var distance = GeoMath.Distance(origin.Point, car.Point) - origin.AccuracyMetres;
		var radius = car.IsInCarPark ? CarParkOriginRadius : CarOriginRadius;
		return distance <= radius ? VehicleKind.Car : VehicleKind.Other;
	}
	#endregion
}
