using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;

namespace ParkingTracker.Infrastructure.Upstream.Features.Shared.Http;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Cuts an envelope into equal tiles so that each request stays small enough for the service.
/// </summary>
public static class GeoBoxTiles
{
	#region Public Methods
	/// <summary>
	/// Splits an envelope into tiles no wider or taller than the span, row by row from the south-west.
	/// </summary>
	/// <param name="envelope">The area to cover.</param>
	/// <param name="maxSpanDegrees">Largest side of a tile, in degrees.</param>
	/// <returns>Tiles that cover the envelope exactly, sharing only their edges.</returns>
	/// <exception cref="ArgumentOutOfRangeException">The span is not a positive number.</exception>
	public static IReadOnlyList<GeoBox> Split(GeoBox envelope, double maxSpanDegrees)
	{
		ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(maxSpanDegrees, 0);
		if (double.IsNaN(maxSpanDegrees) || double.IsInfinity(maxSpanDegrees))
		{
			throw new ArgumentOutOfRangeException(nameof(maxSpanDegrees), maxSpanDegrees, "The span must be a finite number.");
		}

		var rows = Count(envelope.North - envelope.South, maxSpanDegrees);
		var columns = Count(envelope.East - envelope.West, maxSpanDegrees);
		var tiles = new List<GeoBox>(rows * columns);
		for (var row = 0; row < rows; row++)
		{
			var south = Edge(envelope.South, envelope.North, row, rows);
			var north = Edge(envelope.South, envelope.North, row + 1, rows);
			for (var column = 0; column < columns; column++)
			{
				tiles.Add(new GeoBox(south, Edge(envelope.West, envelope.East, column, columns), north, Edge(envelope.West, envelope.East, column + 1, columns)));
			}
		}

		return tiles;
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Counts the tiles needed along one axis, tolerating rounding noise at exact divisions.
	/// </summary>
	/// <param name="length">Length of the axis in degrees.</param>
	/// <param name="maxSpan">Largest tile side in degrees.</param>
	/// <returns>At least one tile.</returns>
	private static int Count(double length, double maxSpan)
	{
		return Math.Max(1, (int)Math.Ceiling((length / maxSpan) - 1e-9));
	}

	/// <summary>
	/// Computes the edge at an index along an axis; the last edge is the envelope's own so no rounding gap remains.
	/// </summary>
	/// <param name="start">Start of the axis.</param>
	/// <param name="end">End of the axis.</param>
	/// <param name="index">Edge index, from 0 to the count.</param>
	/// <param name="count">Number of tiles along the axis.</param>
	/// <returns>The edge coordinate.</returns>
	private static double Edge(double start, double end, int index, int count)
	{
		return index == count ? end : start + ((end - start) * index / count);
	}
	#endregion
}
