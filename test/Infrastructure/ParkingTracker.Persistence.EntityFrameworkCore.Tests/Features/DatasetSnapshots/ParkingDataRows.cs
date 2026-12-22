using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Models;
using ParkingTracker.Domain.Features.CoverageAreas.Aggregates;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.PaidHours.ValueObjects;
using ParkingTracker.Domain.Features.Sectors.ValueObjects;
using ParkingTracker.Domain.Features.Sectors.ValueObjects.HouseNumbers;
using ParkingTracker.Domain.Features.Sectors.ValueObjects.Municipalities;
using ParkingTracker.Domain.Features.Shared.Services.Geo;
using ParkingTracker.Domain.Features.Shared.ValueObjects;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Mercator;
using ParkingTracker.Domain.Features.Zones.ValueObjects;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Addresses;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Mailles;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Surfaces;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Works;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Tests.Features.DatasetSnapshots;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Builds the sample rows of every snapshot table for the stager and reader tests, around fixed positions in Brussels,
///              and turns a list into the asynchronous stream the stager takes.
/// </summary>
internal static class ParkingDataRows
{
	#region Static Instances
	/// <summary>
	/// A position inside the box of <see cref="Box"/>.
	/// </summary>
	public static readonly GeoPoint Inside = new(50.85, 4.35);

	/// <summary>
	/// A position far outside the box of <see cref="Box"/>.
	/// </summary>
	public static readonly GeoPoint Outside = new(50.95, 4.45);

	/// <summary>
	/// A bounding box in EPSG:4326 around <see cref="Inside"/>.
	/// </summary>
	public static readonly GeoBox Box = new(50.84, 4.34, 50.86, 4.36);
	#endregion

	#region Public Methods
	/// <summary>
	/// Gives the area that serves a source: the region for the rules, roadworks, car parks, charging points and municipality outlines, the City of
	/// Brussels for the others.
	/// </summary>
	/// <param name="source">The source.</param>
	/// <returns>The area code.</returns>
	public static AreaCode AreaOf(SourceKind source)
	{
		return source is SourceKind.Rules or SourceKind.Works or SourceKind.CarParks or SourceKind.Chargers or SourceKind.AreaOutlines or SourceKind.Mailles or SourceKind.Municipalities or SourceKind.CitySectors or SourceKind.ToleranceSectors or SourceKind.VehicleMakes or SourceKind.VehicleModels ? AreaCode.Region : AreaCode.Create("bruxelles").Value;
	}

	/// <summary>
	/// Makes the coverage area that serves a source, without datasets.
	/// </summary>
	/// <param name="source">The source.</param>
	/// <returns>The area.</returns>
	public static CoverageArea AreaServing(SourceKind source)
	{
		var code = AreaOf(source);
		return CoverageArea.Create(code, code.IsRegion ? AreaKind.Region : AreaKind.Municipality).Value;
	}

	/// <summary>
	/// Streams a list one item at a time, yielding to the scheduler between items, as a paged fetch would.
	/// </summary>
	/// <typeparam name="T">The item type.</typeparam>
	/// <param name="items">The items.</param>
	/// <returns>The stream.</returns>
	public static async IAsyncEnumerable<T> Stream<T>(IEnumerable<T> items)
	{
		foreach (var item in items)
		{
			await Task.Yield();
			yield return item;
		}
	}

	/// <summary>
	/// Makes a square surface around a position.
	/// </summary>
	/// <param name="center">The centre.</param>
	/// <param name="halfSide">Half of the side in metres.</param>
	/// <returns>The surface, one closed ring.</returns>
	public static SurfaceShape Square(GeoPoint center, double halfSide = 100)
	{
		var middle = WebMercator.ToMercator(center);
		MercatorPoint[] ring =
		[
			new(middle.X - halfSide, middle.Y - halfSide),
			new(middle.X + halfSide, middle.Y - halfSide),
			new(middle.X + halfSide, middle.Y + halfSide),
			new(middle.X - halfSide, middle.Y + halfSide),
			new(middle.X - halfSide, middle.Y - halfSide),
		];
		return new SurfaceShape([[ring]]);
	}

	/// <summary>
	/// Makes the outline of a municipality as a rectangle in Web Mercator metres.
	/// </summary>
	/// <param name="area">The area code of the municipality; the outline's names are built from it.</param>
	/// <param name="nationalCode">The national code.</param>
	/// <param name="minX">The western edge.</param>
	/// <param name="minY">The southern edge.</param>
	/// <param name="maxX">The eastern edge.</param>
	/// <param name="maxY">The northern edge.</param>
	/// <returns>The outline.</returns>
	public static AreaOutline Outline(string area, string nationalCode, double minX, double minY, double maxX, double maxY)
	{
		MercatorPoint[] ring = [new(minX, minY), new(maxX, minY), new(maxX, maxY), new(minX, maxY), new(minX, minY)];
		return new AreaOutline(AreaCode.Create(area).Value, nationalCode, area, area, new SurfaceShape([[ring]]));
	}

	/// <summary>
	/// Makes a street surface.
	/// </summary>
	/// <param name="id">The identifier upstream gave.</param>
	/// <param name="center">The centre.</param>
	/// <returns>The surface.</returns>
	public static ZoneSurface Zone(string? id, GeoPoint center) => new(id, $"Zone {id}", $"Zone {id} NL", "Bruxelles", 3, "A1", Square(center));

	/// <summary>
	/// Makes an on-street space.
	/// </summary>
	/// <param name="position">The position.</param>
	/// <param name="reservation">The reservation type.</param>
	/// <returns>The space.</returns>
	public static ReservedSpace Space(GeoPoint position, int reservation = 4) => new(position, reservation);

	/// <summary>
	/// Makes a maille.
	/// </summary>
	/// <param name="code">The zone code.</param>
	/// <param name="center">The centre.</param>
	/// <returns>The maille.</returns>
	public static SectorMaille Maille(string code, GeoPoint center) => new(code, null, Square(center, 50));

	/// <summary>
	/// Makes an address point.
	/// </summary>
	/// <param name="text">The house number as written.</param>
	/// <param name="position">The position.</param>
	/// <returns>The address point.</returns>
	public static AddressPoint Address(string text, GeoPoint position) => new(text, HouseNumber.Parse(text)!, WebMercator.ToMercator(position));

	/// <summary>
	/// Makes a parking rule with its validity texts.
	/// </summary>
	/// <param name="code">The zone code.</param>
	/// <returns>The rule.</returns>
	public static ParkingRuleEntry Rule(string code)
	{
		var rule = new ParkingRule(ZoneType.Payable, "Rule " + code, new HashSet<DayOfWeek> { DayOfWeek.Tuesday, DayOfWeek.Monday }, "09:00", "18:00", true, 2.50m, 30, 120, null);
		return new ParkingRuleEntry(code, rule, "2026-01-01", null);
	}

	/// <summary>
	/// Makes a roadwork at points.
	/// </summary>
	/// <param name="title">The title.</param>
	/// <param name="position">The position.</param>
	/// <returns>The work with its validity texts.</returns>
	public static WorkEntry WorkAt(string title, GeoPoint position)
	{
		return new WorkEntry(new WorkItem(WorkKind.Works, [position], null, title, "Rue 1", "Rue 9", "Rue 2", "Contractor", "https://example.test/" + title), "2026-12-01", "2026-12-24");
	}

	/// <summary>
	/// Makes an event on a surface.
	/// </summary>
	/// <param name="title">The title.</param>
	/// <param name="center">The centre.</param>
	/// <returns>The event with its validity texts.</returns>
	public static WorkEntry EventOn(string title, GeoPoint center)
	{
		return new WorkEntry(new WorkItem(WorkKind.Event, null, Square(center, 30), title, "Place", null, null, string.Empty, string.Empty), null, "2026-12-31");
	}

	/// <summary>
	/// Makes a car park.
	/// </summary>
	/// <param name="name">The name.</param>
	/// <param name="position">The position.</param>
	/// <returns>The car park.</returns>
	public static CarPark Park(string name, GeoPoint position) => new(position, name, "Rue 1", "250", null, "Operator", "02 123 45 67", "2.1");

	/// <summary>
	/// Makes a charging point.
	/// </summary>
	/// <param name="position">The position.</param>
	/// <returns>The charging point.</returns>
	public static ChargingPoint Charger(GeoPoint position) => new(position, "Operator", "4", "22 kW", "Type 2", "AC");

	/// <summary>
	/// Makes the fingerprint of a City document.
	/// </summary>
	/// <param name="sha256">The hash of the document.</param>
	/// <returns>The fingerprint.</returns>
	public static SourceFingerprint Document(string sha256) => new("https://example.test/list.pdf", "\"tag\"", 1024, "Tue, 01 Dec 2026 10:00:00 GMT", sha256);
	#endregion
}
