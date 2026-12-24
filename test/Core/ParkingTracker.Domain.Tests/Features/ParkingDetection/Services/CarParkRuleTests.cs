using ParkingTracker.Domain.Features.ParkingDetection.Services;
using ParkingTracker.Domain.Features.ParkingDetection.ValueObjects;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using ParkingTracker.Domain.Features.Zones.ValueObjects;

namespace ParkingTracker.Domain.Tests.Features.ParkingDetection.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="CarParkRule"/> (ADR-0055): a guess needs a lost signal and a car park near it, and names the car
///              park only when no other one is about as near.
/// </summary>
public sealed class CarParkRuleTests
{
	#region Static Instances
	/// <summary>
	/// The last fix before the signal was lost.
	/// </summary>
	private static readonly GpsFix Loss = new(new GeoPoint(50.85, 4.35), 8, 5, new DateTimeOffset(2026, 12, 21, 10, 0, 0, TimeSpan.Zero));
	#endregion

	#region Test Infrastructure
	/// <summary>
	/// Builds a car park north of the lost signal.
	/// </summary>
	/// <param name="name">Its name.</param>
	/// <param name="metres">How far it is.</param>
	/// <returns>The car park.</returns>
	private static CarPark At(string? name, double metres)
	{
		return new CarPark(new GeoPoint(Loss.Point.Latitude + (metres / 111_195.0), Loss.Point.Longitude), name, string.Empty, null, null, null, null, null);
	}
	#endregion

	#region Guess Tests
	/// <summary>
	/// Verifies that being near a car park says nothing while the signal was not lost.
	/// </summary>
	[Fact]
	public void Guess_SignalNotLost_ShouldBeNothing()
	{
		CarParkRule.Guess(null, [At("Centre", 5)]).Should().BeNull();
	}

	/// <summary>
	/// Verifies that a lost signal says nothing without a list or with every car park too far.
	/// </summary>
	[Fact]
	public void Guess_NoCarParkNear_ShouldBeNothing()
	{
		CarParkRule.Guess(Loss, []).Should().BeNull();
		CarParkRule.Guess(Loss, [At("Centre", 155)]).Should().BeNull();
	}

	/// <summary>
	/// Verifies that the only car park near is named and the car is placed where the signal was lost.
	/// </summary>
	[Fact]
	public void Guess_OneCarParkNear_ShouldNameIt()
	{
		CarParkRule.Guess(Loss, [At("Far", 900), At("Centre", 145)]).Should().Be(new CarParkGuess(Loss, "Centre"));
	}

	/// <summary>
	/// Verifies that the nearest of two car parks is named only when the other is clearly farther.
	/// </summary>
	/// <param name="secondMetres">How far the second one is; the first is at 40 m.</param>
	/// <param name="expected">The name, or <see langword="null"/>.</param>
	[Theory]
	[InlineData(85, null)]
	[InlineData(95, "Centre")]
	public void Guess_TwoCarParks_ShouldNameOnlyAClearOne(double secondMetres, string? expected)
	{
		CarParkRule.Guess(Loss, [At("Second", secondMetres), At("Centre", 40)]).Should().Be(new CarParkGuess(Loss, expected));
	}
	#endregion
}
