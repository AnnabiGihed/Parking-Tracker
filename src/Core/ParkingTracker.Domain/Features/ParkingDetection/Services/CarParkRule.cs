using ParkingTracker.Domain.Features.ParkingDetection.ValueObjects;
using ParkingTracker.Domain.Features.Shared.Services.Geo;
using ParkingTracker.Domain.Features.Zones.ValueObjects;

namespace ParkingTracker.Domain.Features.ParkingDetection.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Guesses that the car was driven into a car park (ADR-0055): the signal was lost during the drive, near a published car
///              park. Being near one is never enough, because streets with paid parking run past every car park. Pure and without state.
/// </summary>
public static class CarParkRule
{
	#region Constants
	/// <summary>
	/// The distance in metres from the place where the signal was lost up to which a car park can be the one that was entered. A car park
	/// is published as one point, which can lie on another side of the block than the entrance that was used.
	/// </summary>
	public const double EntranceRadius = 150;

	/// <summary>
	/// How many metres farther the second car park must be for the nearest one to be named.
	/// </summary>
	public const double NameMargin = 50;
	#endregion

	#region Public Methods
	/// <summary>
	/// Guesses whether the car stands in a car park.
	/// </summary>
	/// <param name="lastFixBeforeLoss">The last good fix before the signal was lost, or <see langword="null"/> when it was not lost.</param>
	/// <param name="carParks">The published car parks; empty when the list is not known.</param>
	/// <returns>The guess, or <see langword="null"/> when nothing says that the car is in a car park.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="carParks"/> is <see langword="null"/>.</exception>
	public static CarParkGuess? Guess(GpsFix? lastFixBeforeLoss, IReadOnlyList<CarPark> carParks)
	{
		ArgumentNullException.ThrowIfNull(carParks);
		if (lastFixBeforeLoss is null)
		{
			return null;
		}

		var nearest = carParks
			.Select(carPark => (CarPark: carPark, Distance: GeoMath.Distance(carPark.Point, lastFixBeforeLoss.Point)))
			.OrderBy(candidate => candidate.Distance)
			.Take(2)
			.ToList();
		if (nearest.Count == 0 || nearest[0].Distance > EntranceRadius)
		{
			return null;
		}

		var isOnlyCandidate = nearest.Count == 1 || nearest[1].Distance - nearest[0].Distance >= NameMargin;
		return new CarParkGuess(lastFixBeforeLoss, isOnlyCandidate ? nearest[0].CarPark.Name : null);
	}
	#endregion
}
