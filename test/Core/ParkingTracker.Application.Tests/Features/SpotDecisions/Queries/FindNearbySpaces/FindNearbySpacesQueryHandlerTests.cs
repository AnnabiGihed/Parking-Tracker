using NSubstitute;
using ParkingTracker.Application.Features.Availability.Services;
using ParkingTracker.Application.Features.SpotDecisions.Abstractions;
using ParkingTracker.Application.Features.SpotDecisions.Queries.FindNearbySpaces;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using ParkingTracker.Domain.Features.Zones.ValueObjects;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Application.Tests.Features.SpotDecisions.Queries.FindNearbySpaces;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="FindNearbySpacesQueryHandler"/>: the spaces within 60 metres nearest first, read with the grid
///              box that does not depend on where in the cell the car is, and a failed read is a failure.
/// </summary>
public sealed class FindNearbySpacesQueryHandlerTests
{
	#region Static Instances
	/// <summary>
	/// The place of the car.
	/// </summary>
	private static readonly GeoPoint Car = new(50.8251, 4.3606);
	#endregion

	#region Handle Tests
	/// <summary>
	/// Verifies that only spaces within 60 metres are returned, nearest first.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_Spaces_ShouldReturnThoseWithinSixtyMetresNearestFirst()
	{
		var near = SpaceNorth(3);
		var middle = SpaceNorth(40);
		var parking = Answering(Result.Success<IReadOnlyList<ReservedSpace>>([SpaceNorth(70), middle, near]));
		var handler = new FindNearbySpacesQueryHandler(parking);

		var result = await handler.Handle(new FindNearbySpacesQuery(Car.Latitude, Car.Longitude), CancellationToken.None);

		result.Value.Should().Equal(near, middle);
	}

	/// <summary>
	/// Verifies that the read uses the box of the grid cell, the same for another place of that cell.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_ShouldReadTheBoxOfTheGridCell()
	{
		var parking = Answering(Result.Success<IReadOnlyList<ReservedSpace>>([]));
		var handler = new FindNearbySpacesQueryHandler(parking);
		var elsewhere = new GeoPoint(Car.Latitude + 0.0002, Car.Longitude + 0.0002);

		await handler.Handle(new FindNearbySpacesQuery(Car.Latitude, Car.Longitude), CancellationToken.None);
		await handler.Handle(new FindNearbySpacesQuery(elsewhere.Latitude, elsewhere.Longitude), CancellationToken.None);

		SegmentLookup.BoxFor(elsewhere).Should().Be(SegmentLookup.BoxFor(Car));
		await parking.Received(2).GetSpacesAsync(SegmentLookup.BoxFor(Car), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a failed read is returned as a failure, never as an empty list.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_ReadFails_ShouldReturnTheFailure()
	{
		var down = new Error("ParkingBrussels.Offline", "offline");
		var handler = new FindNearbySpacesQueryHandler(Answering(Result.Failure<IReadOnlyList<ReservedSpace>>(down)));

		var result = await handler.Handle(new FindNearbySpacesQuery(Car.Latitude, Car.Longitude), CancellationToken.None);

		result.IsFailure.Should().BeTrue();
		result.Error.Should().Be(down);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Builds an ordinary space north of the car.
	/// </summary>
	/// <param name="metres">The distance.</param>
	/// <returns>The space.</returns>
	private static ReservedSpace SpaceNorth(double metres) => new(new GeoPoint(Car.Latitude + (metres / 111_195.0), Car.Longitude), 0);

	/// <summary>
	/// Builds the port that answers every read of spaces the same.
	/// </summary>
	/// <param name="answer">The answer.</param>
	/// <returns>The port.</returns>
	private static IParkingBrusselsClient Answering(Result<IReadOnlyList<ReservedSpace>> answer)
	{
		var parking = Substitute.For<IParkingBrusselsClient>();
		parking.GetSpacesAsync(Arg.Any<GeoBox>(), Arg.Any<CancellationToken>()).Returns(answer);
		return parking;
	}
	#endregion
}
