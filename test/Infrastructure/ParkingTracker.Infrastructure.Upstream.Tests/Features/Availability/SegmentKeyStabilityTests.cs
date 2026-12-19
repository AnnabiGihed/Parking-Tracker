using System.Text.Json;
using ParkingTracker.Domain.Features.Availability.Services;
using ParkingTracker.Domain.Features.Availability.ValueObjects;
using ParkingTracker.Domain.Features.Shared.ValueObjects;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Mercator;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Surfaces;
using ParkingTracker.Infrastructure.Upstream.Features.Zones;

namespace ParkingTracker.Infrastructure.Upstream.Tests.Features.Availability;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The key stability evidence that ADR-0045 asks for before the feature is switched on, on the zone surfaces of Ixelles that
///              the recorded parity scenarios hold (<c>test/fixtures/parity</c>, each a real answer of the zone layer of parking.brussels):
///              the segments built from a snapshot published again, with other identifiers and in another order, keep every key; a
///              snapshot whose geometry moved by 12 m keeps them too; a snapshot that moved by 40 m gets keys that no earlier segment held.
///              The repository holds no two recordings of one area taken on different days, so the second snapshot is the first one
///              republished or moved, which is what the rule has to survive.
/// </summary>
public sealed class SegmentKeyStabilityTests
{
	#region Constants
	/// <summary>
	/// The area the recorded surfaces belong to.
	/// </summary>
	private const string Area = "ixelles";

	/// <summary>
	/// The folder of the recorded scenarios, from the repository root.
	/// </summary>
	private const string FixtureFolder = "test/fixtures/parity";

	/// <summary>
	/// The name of the municipality in the zone layer.
	/// </summary>
	private const string Municipality = "IXELLES";
	#endregion

	#region Fixture Tests
	/// <summary>
	/// Verifies that the recordings hold street names, not zone or municipality names, and enough surfaces to build several segments.
	/// </summary>
	[Fact]
	public void RecordedSurfaces_ShouldCarryStreetNamesAndMakeSeveralSegments()
	{
		var surfaces = RecordedSurfaces();

		surfaces.Should().HaveCountGreaterThan(30);
		surfaces.Select(surface => surface.FrenchName).Should().Contain(["Rue du Bailli", "Rue Faider", "Rue Washington"]);
		surfaces.Should().OnlyContain(surface => !string.Equals(surface.FrenchName, surface.Municipality, StringComparison.OrdinalIgnoreCase) && !string.Equals(surface.FrenchName, surface.ZoneCode, StringComparison.OrdinalIgnoreCase));
		SegmentBuilder.Build(Area, surfaces, []).Should().HaveCountGreaterThan(5);
	}

	/// <summary>
	/// Verifies that the same surfaces published again, without identifiers and in another order, give the same keys.
	/// </summary>
	[Fact]
	public void Build_SnapshotPublishedAgain_ShouldKeepEveryKey()
	{
		var surfaces = RecordedSurfaces();
		var first = SegmentBuilder.Build(Area, surfaces, []);

		var again = SegmentBuilder.Build(Area, [.. Enumerable.Reverse(Moved(surfaces, 0))], first);
		var withoutHistory = SegmentBuilder.Build(Area, [.. Enumerable.Reverse(Moved(surfaces, 0))], []);

		again.Select(segment => segment.Key).Should().Equal(first.Select(segment => segment.Key));
		withoutHistory.Select(segment => segment.Key).Should().Equal(first.Select(segment => segment.Key), "the key depends on the street and the ordinal, not on the history");
	}

	/// <summary>
	/// Verifies that a snapshot whose geometry moved by 12 m keeps every key.
	/// </summary>
	[Fact]
	public void Build_SnapshotMovedByTwelveMetres_ShouldKeepEveryKey()
	{
		var surfaces = RecordedSurfaces();
		var first = SegmentBuilder.Build(Area, surfaces, []);

		var moved = SegmentBuilder.Build(Area, Moved(surfaces, 12), first);

		moved.Select(segment => segment.Key).Should().Equal(first.Select(segment => segment.Key));
	}

	/// <summary>
	/// Verifies that a snapshot whose geometry moved by 40 m gets only keys that no earlier segment held.
	/// </summary>
	[Fact]
	public void Build_SnapshotMovedByFortyMetres_ShouldGetKeysNoEarlierSegmentHeld()
	{
		var surfaces = RecordedSurfaces();
		var first = SegmentBuilder.Build(Area, surfaces, []);

		var moved = SegmentBuilder.Build(Area, Moved(surfaces, 40), first);

		moved.Select(segment => segment.Key).Should().NotIntersectWith(first.Select(segment => segment.Key)).And.OnlyHaveUniqueItems();
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Reads the zone surfaces of Ixelles from every recorded scenario, once per identifier.
	/// </summary>
	/// <returns>The surfaces, in a fixed order.</returns>
	private static List<ZoneSurface> RecordedSurfaces()
	{
		var surfaces = new Dictionary<string, ZoneSurface>(StringComparer.Ordinal);
		foreach (var file in Directory.EnumerateFiles(FixturesDirectory(), "*.json", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
		{
			using var document = JsonDocument.Parse(File.ReadAllText(file));
			if (document.RootElement.ValueKind != JsonValueKind.Object || !document.RootElement.TryGetProperty("url", out var url) || url.GetString()?.Contains("regulation_zones", StringComparison.Ordinal) != true || !document.RootElement.TryGetProperty("body", out var body) || body.ValueKind != JsonValueKind.Object)
			{
				continue;
			}

			var parsed = ZoneSurfaceParser.Parse(body.GetRawText());
			foreach (var surface in parsed.Value.Where(surface => string.Equals(surface.Municipality, Municipality, StringComparison.Ordinal) && surface.Id is not null))
			{
				_ = surfaces.TryAdd(surface.Id!, surface);
			}
		}

		return [.. surfaces.Values];
	}

	/// <summary>
	/// Moves surfaces east on the ground, as a snapshot drawn again a little elsewhere would be, without identifiers.
	/// </summary>
	/// <param name="surfaces">The surfaces.</param>
	/// <param name="metres">The distance on the ground; a Web Mercator unit is longer than a metre at this latitude.</param>
	/// <returns>The moved surfaces.</returns>
	private static List<ZoneSurface> Moved(List<ZoneSurface> surfaces, double metres)
	{
		return [.. surfaces.Select(surface => Move(surface, metres / SegmentGeometry.GroundMetresPerUnit(surface.Bounds)))];
	}

	/// <summary>
	/// Makes a copy of a surface moved east by Mercator units.
	/// </summary>
	/// <param name="surface">The surface.</param>
	/// <param name="units">The distance in Mercator units.</param>
	/// <returns>The moved surface, without an identifier.</returns>
	private static ZoneSurface Move(ZoneSurface surface, double units)
	{
		var polygons = surface.Shape.Polygons
			.Select(rings => (IReadOnlyList<IReadOnlyList<MercatorPoint>>)[.. rings.Select(ring => (IReadOnlyList<MercatorPoint>)[.. ring.Select(point => new MercatorPoint(point.X + units, point.Y))])])
			.ToList();
		return new ZoneSurface(null, surface.FrenchName, surface.DutchName, surface.Municipality, surface.ColourCode, surface.ZoneCode, new SurfaceShape(polygons));
	}

	/// <summary>
	/// Looks for the folder of the recorded scenarios above the test output.
	/// </summary>
	/// <returns>The full path of the folder.</returns>
	/// <exception cref="DirectoryNotFoundException">The folder was not found above the test output.</exception>
	private static string FixturesDirectory()
	{
		for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
		{
			var candidate = Path.Combine(directory.FullName, FixtureFolder);
			if (Directory.Exists(candidate))
			{
				return candidate;
			}
		}

		throw new DirectoryNotFoundException($"{FixtureFolder} was not found above {AppContext.BaseDirectory}.");
	}
	#endregion
}
