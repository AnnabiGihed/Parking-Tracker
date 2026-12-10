using ParkingTracker.Domain.Features.Cars.ValueObjects;
using ParkingTracker.Domain.Features.ParkingDetection.ValueObjects;
using ParkingTracker.Domain.Features.Shared.Services.Geo;

namespace ParkingTracker.Domain.Features.ParkingDetection.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Decides whether the user has driven away from the saved car, so that the parked state can end by itself. The user
///              has left when an in-vehicle transition came after the car was saved and the phone then either went at vehicle
///              speed or, before any exit from the vehicle, was further from the car than <see cref="DepartureDistance"/> once the
///              accuracy of the fix is deducted: a far fix after an exit is a walk, which a wrong in-vehicle transition must not
///              turn into a drive.
///              Pure: it reads what <see cref="ParkingDetector"/> knows and has no state. A bus or the car of someone else counts as
///              a vehicle too, which is the known limit of this rule.
/// </summary>
public static class CarDeparture
{
	#region Constants
	/// <summary>
	/// Distance in metres from the car, less the accuracy of the fix, beyond which a phone in a vehicle has driven away: more than
	/// the scatter of a fix and more than a walk to a nearby shop.
	/// </summary>
	public const double DepartureDistance = 150;
	#endregion

	#region Public Methods
	/// <summary>
	/// Tells whether the user has driven away from the saved car.
	/// </summary>
	/// <param name="car">The saved car.</param>
	/// <param name="vehicleEnteredAt">When the latest in-vehicle transition was entered, or <see langword="null"/> when none was.</param>
	/// <param name="vehicleExitedAt">When the latest in-vehicle transition was left, or <see langword="null"/> when none was.</param>
	/// <param name="lastGoodFix">The last good fix of the phone, or <see langword="null"/> when there is none.</param>
	/// <param name="lastVehicleFix">The last fix at vehicle speed (<see cref="ParkingDetector.WalkingSpeed"/>), or <see langword="null"/> when there is none.</param>
	/// <returns><see langword="true"/> when the user has left the spot by vehicle.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="car"/> is <see langword="null"/>.</exception>
	public static bool HasLeft(ParkedCar car, DateTimeOffset? vehicleEnteredAt, DateTimeOffset? vehicleExitedAt, GpsFix? lastGoodFix, GpsFix? lastVehicleFix)
	{
		ArgumentNullException.ThrowIfNull(car);
		if (vehicleEnteredAt is not { } entered || entered <= car.Time)
		{
			return false;
		}

		return WentAtVehicleSpeed(lastVehicleFix, entered) || IsFarFromCar(car, lastGoodFix, entered, vehicleExitedAt);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Tells whether a fix at vehicle speed was taken after the vehicle was entered.
	/// </summary>
	/// <param name="lastVehicleFix">The last fix at vehicle speed, or <see langword="null"/>.</param>
	/// <param name="entered">When the vehicle was entered.</param>
	/// <returns><see langword="true"/> when such a fix exists.</returns>
	private static bool WentAtVehicleSpeed(GpsFix? lastVehicleFix, DateTimeOffset entered)
	{
		return lastVehicleFix is not null && lastVehicleFix.Time > entered;
	}

	/// <summary>
	/// Tells whether a good fix taken while in the vehicle (after the enter and not after a later exit) lies further from the car than <see cref="DepartureDistance"/>,
	/// less the accuracy of the fix.
	/// </summary>
	/// <param name="car">The saved car.</param>
	/// <param name="lastGoodFix">The last good fix, or <see langword="null"/>.</param>
	/// <param name="entered">When the vehicle was entered.</param>
	/// <param name="exited">When the vehicle was left, or <see langword="null"/> when it was not.</param>
	/// <returns><see langword="true"/> when the phone is surely far from the car.</returns>
	private static bool IsFarFromCar(ParkedCar car, GpsFix? lastGoodFix, DateTimeOffset entered, DateTimeOffset? exited)
	{
		var leftBeforeFix = exited is { } left && left > entered && lastGoodFix is not null && lastGoodFix.Time > left;
		return lastGoodFix is not null
			&& lastGoodFix.Time > entered
			&& !leftBeforeFix
			&& GeoMath.Distance(lastGoodFix.Point, car.Point) - lastGoodFix.AccuracyMetres > DepartureDistance;
	}
	#endregion
}
