using NSubstitute;
using ParkingTracker.Application.Features.Availability.Services;
using ParkingTracker.Application.Features.SpotDecisions.Abstractions;
using ParkingTracker.Domain.Features.Shared.Services.Geo;
using ParkingTracker.Domain.Features.Shared.ValueObjects;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Mercator;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Surfaces;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Application.Tests.Features.Availability;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="SegmentLookup"/>: two places of one cell of the fixed grid ask for the identical box, so the request
///              does not say where in the cell the car is, a place at the edge of its cell still reaches the surface it stands on, and a failed
///              read of the zones finds no segment.
/// </summary>
public sealed class SegmentLookupTests
{
	#region Box Tests
	/// <summary>
	/// Verifies that two places in one cell give the identical box.
	/// </summary>
	[Fact]
	public void BoxFor_TwoPlacesInOneCell_ShouldGiveTheSameBox()
	{
		var first = SegmentLookup.BoxFor(new GeoPoint(50.8251, 4.3612));
		var second = SegmentLookup.BoxFor(new GeoPoint(50.8279, 4.3678));

		second.Should().Be(first);
	}

	/// <summary>
	/// Verifies that places in different cells give different boxes, and that the box holds the place with a margin of at least the lookup delta.
	/// </summary>
	[Fact]
	public void BoxFor_Place_ShouldHoldItWithTheMarginAndDifferByCell()
	{
		var place = new GeoPoint(50.8251, 4.3612);

		var box = SegmentLookup.BoxFor(place);

		box.South.Should().BeLessThanOrEqualTo(place.Latitude - AvailabilityRules.LookupDelta);
		box.North.Should().BeGreaterThanOrEqualTo(place.Latitude + AvailabilityRules.LookupDelta);
		box.West.Should().BeLessThanOrEqualTo(place.Longitude - AvailabilityRules.LookupDelta);
		box.East.Should().BeGreaterThanOrEqualTo(place.Longitude + AvailabilityRules.LookupDelta);
		AvailabilityRules.LookupMargin.Should().BeGreaterThanOrEqualTo(AvailabilityRules.LookupDelta);
		SegmentLookup.BoxFor(new GeoPoint(50.8251 + AvailabilityRules.LookupCellLatitude, 4.3612)).Should().NotBe(box);
	}

	/// <summary>
	/// Verifies that a place at the very edge of its cell has the surface just across the edge inside the box.
	/// </summary>
	[Fact]
	public void BoxFor_PlaceAtTheCellEdge_ShouldReachTheNeighbouringSide()
	{
		var edge = new GeoPoint(Math.Ceiling(50.82 / AvailabilityRules.LookupCellLatitude) * AvailabilityRules.LookupCellLatitude - 1e-9, 4.36);

		var box = SegmentLookup.BoxFor(edge);

		box.North.Should().BeGreaterThan(edge.Latitude + AvailabilityRules.LookupDelta);
	}
	#endregion

	#region FindAsync Tests
	/// <summary>
	/// Verifies that the request of the lookup is the box of the cell, whatever the place in it, and that the segment of the surface under the
	/// place is found.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Find_PlaceOnSurface_ShouldAskTheCellBoxAndGiveTheSegment()
	{
		var zones = Substitute.For<IParkingBrusselsClient>();
		var place = new GeoPoint(50.8250, 4.3606);
		zones.GetZonesAsync(Arg.Any<GeoBox>(), Arg.Any<CancellationToken>()).Returns(Result.Success<IReadOnlyList<ZoneSurface>>([OnPlace(place, "k1")]));

		var segment = await new SegmentLookup(zones).FindAsync(place, 5);

		segment.Should().Be("k1");
		await zones.Received(1).GetZonesAsync(SegmentLookup.BoxFor(place), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a failed read of the zones finds no segment.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Find_ZonesFail_ShouldGiveNone()
	{
		var zones = Substitute.For<IParkingBrusselsClient>();
		zones.GetZonesAsync(Arg.Any<GeoBox>(), Arg.Any<CancellationToken>()).Returns(Result.Failure<IReadOnlyList<ZoneSurface>>(new Error("x", "y")));

		(await new SegmentLookup(zones).FindAsync(new GeoPoint(50.8250, 4.3606), 5)).Should().BeNull();
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Builds a small square surface that holds a place.
	/// </summary>
	/// <param name="place">The place.</param>
	/// <param name="segment">The segment key.</param>
	/// <returns>The surface.</returns>
	private static ZoneSurface OnPlace(GeoPoint place, string segment)
	{
		var center = WebMercator.ToMercator(place);
		const double half = 0.0002;
		var ring = new[]
		{
			new MercatorPoint(center.X - half, center.Y - half),
			new MercatorPoint(center.X + half, center.Y - half),
			new MercatorPoint(center.X + half, center.Y + half),
			new MercatorPoint(center.X - half, center.Y + half),
			new MercatorPoint(center.X - half, center.Y - half),
		};
		return new ZoneSurface("1", "Rue", "Straat", "IXELLES", 1, null, new SurfaceShape([[ring]]), segment);
	}
	#endregion
}
