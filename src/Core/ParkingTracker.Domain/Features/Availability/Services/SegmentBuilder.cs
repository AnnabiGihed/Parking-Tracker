using ParkingTracker.Domain.Features.Availability.ValueObjects;
using ParkingTracker.Domain.Features.Shared.Services.Geo;
using ParkingTracker.Domain.Features.Shared.ValueObjects;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Mercator;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Surfaces;

namespace ParkingTracker.Domain.Features.Availability.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Builds the street segments of a municipality from its published zone surfaces (ADR-0045 section 1), as a pure function.
///              A segment never splits the two sides of a stretch and is about 100 m long. It keeps the key of the earlier segment it still
///              covers, so a key that an older app may hold never passes to another place.
/// </summary>
public static class SegmentBuilder
{
	#region Constants
	/// <summary>
	/// The length in metres from which a block is complete.
	/// </summary>
	public const double TargetMetres = 100;

	/// <summary>
	/// The length in metres that a block may not exceed by taking one more surface, once it holds <see cref="MinimumMetres"/>.
	/// </summary>
	public const double MaximumMetres = 200;

	/// <summary>
	/// The length in metres under which a piece joins its neighbour.
	/// </summary>
	public const double MinimumMetres = 50;

	/// <summary>
	/// The largest movement in metres of a block that keeps its previous key.
	/// </summary>
	public const double KeyMovementMetres = 20;

	/// <summary>
	/// The distance in metres along the street under which two surfaces stand at the same place, such as the two sides of a stretch.
	/// </summary>
	public const double StationMetres = 10;
	#endregion

	#region Public Methods
	/// <summary>
	/// Builds the segments of a municipality.
	/// </summary>
	/// <param name="areaCode">The code of the municipality area the surfaces were published for.</param>
	/// <param name="surfaces">The published zone surfaces of the area.</param>
	/// <param name="previous">Every segment built earlier for the area, retired ones included: their keys are kept by the blocks that did not move and are never given to another block.</param>
	/// <returns>The segments, ordered by street and ordinal, each with a distinct key.</returns>
	/// <exception cref="ArgumentException"><paramref name="areaCode"/> is <see langword="null"/> or blank.</exception>
	/// <exception cref="ArgumentNullException"><paramref name="surfaces"/> or <paramref name="previous"/> is <see langword="null"/>.</exception>
	public static IReadOnlyList<AvailabilitySegment> Build(string areaCode, IReadOnlyList<ZoneSurface> surfaces, IReadOnlyList<AvailabilitySegment> previous)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(areaCode);
		ArgumentNullException.ThrowIfNull(surfaces);
		ArgumentNullException.ThrowIfNull(previous);
		var streets = surfaces
			.Select(surface => new Piece(surface, SegmentKey.StreetOf(surface.FrenchName, surface.DutchName), SegmentGeometry.LengthMetres(surface.Shape)))
			.Where(piece => piece.Street.Length > 0 && piece.Length > 0)
			.GroupBy(piece => piece.Street, StringComparer.Ordinal)
			.OrderBy(group => group.Key, StringComparer.Ordinal)
			.ToList();
		var used = new HashSet<string>(StringComparer.Ordinal);
		var reserved = previous.Select(segment => segment.Key).ToHashSet(StringComparer.Ordinal);
		var segments = new List<AvailabilitySegment>();
		foreach (var street in streets)
		{
			var blocks = Pack(GroupIntoStations(OrderAlongStreet([.. street])));
			var earlier = previous.Where(segment => string.Equals(SegmentKey.StreetOf(segment.FrenchStreet, segment.DutchStreet), street.Key, StringComparison.Ordinal)).ToList();
			var kept = KeepKeys(blocks, earlier);
			for (var index = 0; index < blocks.Count; index++)
			{
				if (kept[index] is { } key)
				{
					_ = used.Add(key);
				}
			}

			for (var index = 0; index < blocks.Count; index++)
			{
				var key = kept[index] ?? NewKey(areaCode, street.Key, index + 1, used, reserved);
				segments.Add(ToSegment(key, areaCode, blocks[index]));
			}
		}

		return segments;
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Puts the surfaces of one street in order along it. The surface at one end of the main direction of the street comes first and each
	/// next one is the nearest of those left, so a curved street is followed and two separate stretches of one name come one after the other.
	/// </summary>
	/// <param name="pieces">The surfaces of the street.</param>
	/// <returns>The surfaces in order.</returns>
	private static List<Piece> OrderAlongStreet(List<Piece> pieces)
	{
		if (pieces.Count < 2)
		{
			return pieces;
		}

		var meanX = pieces.Average(piece => piece.Center.X);
		var meanY = pieces.Average(piece => piece.Center.Y);
		var varianceX = pieces.Sum(piece => Math.Pow(piece.Center.X - meanX, 2));
		var varianceY = pieces.Sum(piece => Math.Pow(piece.Center.Y - meanY, 2));
		var covariance = pieces.Sum(piece => (piece.Center.X - meanX) * (piece.Center.Y - meanY));
		var angle = 0.5 * Math.Atan2(2 * covariance, varianceX - varianceY);
		var along = pieces.ToDictionary(piece => piece, piece => ((piece.Center.X - meanX) * Math.Cos(angle)) + ((piece.Center.Y - meanY) * Math.Sin(angle)));
		var remaining = pieces.OrderBy(piece => along[piece]).ThenBy(piece => piece.Center.X).ThenBy(piece => piece.Center.Y).ToList();
		var ordered = new List<Piece> { remaining[0] };
		remaining.RemoveAt(0);
		while (remaining.Count > 0)
		{
			var last = ordered[^1];
			var next = remaining
				.OrderBy(piece => GeoMath.Distance(last.Center, piece.Center))
				.ThenBy(piece => along[piece])
				.ThenBy(piece => piece.Center.X)
				.ThenBy(piece => piece.Center.Y)
				.First();
			ordered.Add(next);
			_ = remaining.Remove(next);
		}

		return ordered;
	}

	/// <summary>
	/// Groups the surfaces of a street, in order, into stations: a surface that has advanced less than <see cref="StationMetres"/> along the street
	/// since the first surface of the station stands at the same place, which is how the surfaces on the two sides of a stretch meet. The
	/// advance is measured on the direction of the street around the surface, from the chain of centres, so a curved street is followed.
	/// </summary>
	/// <param name="ordered">The surfaces in order along the street.</param>
	/// <returns>The stations, each a list of surfaces.</returns>
	private static List<List<Piece>> GroupIntoStations(List<Piece> ordered)
	{
		var stations = new List<List<Piece>>();
		var progress = 0.0;
		var stationStart = 0.0;
		for (var index = 0; index < ordered.Count; index++)
		{
			if (index > 0)
			{
				progress += Advance(ordered, index);
			}

			if (stations.Count == 0 || progress - stationStart >= StationMetres)
			{
				stations.Add([]);
				stationStart = progress;
			}

			stations[^1].Add(ordered[index]);
		}

		return stations;
	}

	/// <summary>
	/// Measures how far a surface is further along the street than the one before it, in metres on the ground and never negative.
	/// </summary>
	/// <param name="ordered">The surfaces in order along the street.</param>
	/// <param name="index">The position of the surface, from 1.</param>
	/// <returns>The advance in metres.</returns>
	private static double Advance(List<Piece> ordered, int index)
	{
		var behind = ordered[Math.Max(0, index - 2)].Center;
		var ahead = ordered[Math.Min(ordered.Count - 1, index + 2)].Center;
		var step = (X: ordered[index].Center.X - ordered[index - 1].Center.X, Y: ordered[index].Center.Y - ordered[index - 1].Center.Y);
		var direction = (X: ahead.X - behind.X, Y: ahead.Y - behind.Y);
		var norm = Math.Sqrt((direction.X * direction.X) + (direction.Y * direction.Y));
		var units = norm == 0 ? Math.Sqrt((step.X * step.X) + (step.Y * step.Y)) : Math.Max(0, ((step.X * direction.X) + (step.Y * direction.Y)) / norm);
		return units * SegmentGeometry.GroundMetresPerUnit(ordered[index].Surface.Bounds);
	}

	/// <summary>
	/// Packs the stations of a street, in order, into blocks.
	/// </summary>
	/// <param name="stations">The stations in order along the street.</param>
	/// <returns>The blocks, each a list of surfaces.</returns>
	private static List<List<Piece>> Pack(List<List<Piece>> stations)
	{
		var blocks = new List<List<Piece>>();
		var current = new List<Piece>();
		IReadOnlyList<MercatorPoint> hull = [];
		var length = 0.0;
		foreach (var station in stations)
		{
			var stationHull = SegmentGeometry.ConvexHull(station.SelectMany(piece => piece.Hull));
			var grown = SegmentGeometry.ConvexHull([.. hull, .. stationHull]);
			var grownLength = SegmentGeometry.DiameterMetres(grown);
			if (current.Count > 0 && IsComplete(length, grownLength))
			{
				blocks.Add(current);
				current = [];
				grown = stationHull;
				grownLength = SegmentGeometry.DiameterMetres(stationHull);
			}

			current.AddRange(station);
			hull = grown;
			length = grownLength;
		}

		if (current.Count > 0)
		{
			if (blocks.Count > 0 && length < MinimumMetres)
			{
				blocks[^1].AddRange(current);
			}
			else
			{
				blocks.Add(current);
			}
		}

		return blocks;
	}

	/// <summary>
	/// Tells whether a block is closed before it takes the next surface.
	/// </summary>
	/// <param name="blockLength">The extent of street the block covers so far, in metres.</param>
	/// <param name="grownLength">The extent the block would cover with the next surface, in metres.</param>
	/// <returns><see langword="true"/> when the next surface starts a new block.</returns>
	private static bool IsComplete(double blockLength, double grownLength)
	{
		return blockLength >= TargetMetres || (blockLength >= MinimumMetres && grownLength > MaximumMetres);
	}

	/// <summary>
	/// Finds the previous segment whose key each block keeps: the closest one that moved by no more than the limit, each segment used
	/// once, the pairs taken in order of movement.
	/// </summary>
	/// <param name="blocks">The new blocks of the street.</param>
	/// <param name="earlier">The previous segments of the street.</param>
	/// <returns>For each block, the key it keeps, or <see langword="null"/> when it needs a new one.</returns>
	private static string?[] KeepKeys(List<List<Piece>> blocks, List<AvailabilitySegment> earlier)
	{
		var kept = new string?[blocks.Count];
		var taken = new HashSet<string>(StringComparer.Ordinal);
		var pairs = new List<(int Block, AvailabilitySegment Segment, double Movement)>();
		for (var index = 0; index < blocks.Count; index++)
		{
			var bounds = ToShape(blocks[index]).Bounds;
			pairs.AddRange(earlier
				.Select(segment => (Block: index, Segment: segment, Movement: SegmentGeometry.MovementMetres(segment.Bounds, bounds)))
				.Where(pair => pair.Movement <= KeyMovementMetres));
		}

		foreach (var pair in pairs.OrderBy(pair => pair.Movement).ThenBy(pair => pair.Block).ThenBy(pair => pair.Segment.Key, StringComparer.Ordinal))
		{
			kept[pair.Block] ??= taken.Add(pair.Segment.Key) ? pair.Segment.Key : null;
		}

		return kept;
	}

	/// <summary>
	/// Makes the key of the ordinal of a block, moving to the next ordinal while another block of the build or a previous segment already holds the key.
	/// </summary>
	/// <param name="areaCode">The code of the municipality area.</param>
	/// <param name="street">The normalised street name.</param>
	/// <param name="ordinal">The position of the block along the street, from 1.</param>
	/// <param name="used">The keys already given in this build, which receives the new one.</param>
	/// <param name="reserved">The keys of the previous segments, which no new block may take.</param>
	/// <returns>A key that no other block of the build and no previous segment holds.</returns>
	private static string NewKey(string areaCode, string street, int ordinal, HashSet<string> used, HashSet<string> reserved)
	{
		var key = SegmentKey.Create(areaCode, street, ordinal);
		while (reserved.Contains(key) || !used.Add(key))
		{
			ordinal++;
			key = SegmentKey.Create(areaCode, street, ordinal);
		}

		return key;
	}

	/// <summary>
	/// Makes the segment of a block.
	/// </summary>
	/// <param name="key">The key of the segment.</param>
	/// <param name="areaCode">The code of the municipality area.</param>
	/// <param name="block">The surfaces of the block, in order.</param>
	/// <returns>The segment, named after the first surface that has a name.</returns>
	private static AvailabilitySegment ToSegment(string key, string areaCode, List<Piece> block)
	{
		var french = block.Select(piece => piece.Surface.FrenchName.Trim()).FirstOrDefault(name => name.Length > 0) ?? string.Empty;
		var dutch = block.Select(piece => piece.Surface.DutchName.Trim()).FirstOrDefault(name => name.Length > 0) ?? string.Empty;
		return new AvailabilitySegment(key, areaCode, french, dutch, ToShape(block));
	}

	/// <summary>
	/// Joins the polygons of the surfaces of a block into one shape.
	/// </summary>
	/// <param name="block">The surfaces of the block.</param>
	/// <returns>The shape.</returns>
	private static SurfaceShape ToShape(List<Piece> block)
	{
		return new SurfaceShape([.. block.SelectMany(piece => piece.Surface.Shape.Polygons)]);
	}
	#endregion

	#region Nested Types
	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : One surface with what the builder measured on it: its street, its length in metres, the hull of its outer rings and the middle of its bounding box.
	///              It compares by reference, so the builder can use it as a dictionary key without hashing the polygons.
	/// </summary>
	private sealed class Piece
	{
		#region Constructors
		/// <summary>
		/// Initializes a new instance of the <see cref="Piece"/> class.
		/// </summary>
		/// <param name="surface">The zone surface.</param>
		/// <param name="street">The normalised street name.</param>
		/// <param name="length">The length of the surface in metres.</param>
		public Piece(ZoneSurface surface, string street, double length)
		{
			Surface = surface;
			Street = street;
			Length = length;
			Hull = SegmentGeometry.ConvexHull(SegmentGeometry.OuterVertices(surface.Shape));
			Center = new MercatorPoint((surface.Bounds.MinX + surface.Bounds.MaxX) / 2, (surface.Bounds.MinY + surface.Bounds.MaxY) / 2);
		}
		#endregion

		#region Properties
		/// <summary>
		/// Gets the zone surface.
		/// </summary>
		public ZoneSurface Surface { get; }

		/// <summary>
		/// Gets the normalised street name.
		/// </summary>
		public string Street { get; }

		/// <summary>
		/// Gets the length of the surface in metres.
		/// </summary>
		public double Length { get; }

		/// <summary>
		/// Gets the vertices of the convex hull of the outer rings of the surface, which have its diameter.
		/// </summary>
		public IReadOnlyList<MercatorPoint> Hull { get; }

		/// <summary>
		/// Gets the middle of the bounding box of the surface.
		/// </summary>
		public MercatorPoint Center { get; }
		#endregion
	}
	#endregion
}
