using ParkingTracker.Domain.Features.Cars.ValueObjects;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;

namespace ParkingTracker.Domain.Tests.Features.Cars.ValueObjects;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="ParkedCar.IsParkingOf"/> and <see cref="ParkedCar.IsParkedAfter"/> at the boundary of one
///              second, within which two times are the same parking.
/// </summary>
public sealed class ParkedCarTests
{
	#region Static Instances
	/// <summary>
	/// The car.
	/// </summary>
	private static readonly ParkedCar Car = new(new GeoPoint(50.84, 4.35), new DateTimeOffset(2026, 12, 28, 9, 0, 0, TimeSpan.Zero), "Paid", "Rue");
	#endregion

	#region Parking Tests
	/// <summary>
	/// Verifies which times are the same parking and which car is parked after a time.
	/// </summary>
	/// <param name="ticks">The car's time minus the other time.</param>
	/// <param name="sameParking">Whether both are one parking.</param>
	/// <param name="parkedAfter">Whether the car was parked after the other time.</param>
	[Theory]
	[InlineData(0L, true, false)]
	[InlineData(TimeSpan.TicksPerSecond - 1, true, false)]
	[InlineData(TimeSpan.TicksPerSecond, false, true)]
	[InlineData(TimeSpan.TicksPerHour, false, true)]
	[InlineData(1 - TimeSpan.TicksPerSecond, true, false)]
	[InlineData(-TimeSpan.TicksPerSecond, false, false)]
	[InlineData(-TimeSpan.TicksPerHour, false, false)]
	public void IsParkingOfAndIsParkedAfter_AroundOneSecond_ShouldTellParkingAndOrder(long ticks, bool sameParking, bool parkedAfter)
	{
		var other = Car.Time.AddTicks(-ticks);

		Car.IsParkingOf(other).Should().Be(sameParking);
		Car.IsParkedAfter(other).Should().Be(parkedAfter);
	}
	#endregion
}
