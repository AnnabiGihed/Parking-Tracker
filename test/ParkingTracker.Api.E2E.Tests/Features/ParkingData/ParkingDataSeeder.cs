using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ParkingTracker.Backend.Application.Features.Availability.Abstractions;
using ParkingTracker.Backend.Application.Features.Availability.Models;
using ParkingTracker.Backend.Application.Features.CoverageAreas.Abstractions;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Abstractions;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Models;
using ParkingTracker.Domain.Features.Availability.Services;
using ParkingTracker.Domain.Features.CoverageAreas.Aggregates;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.DatasetSnapshots.Aggregates;
using ParkingTracker.Domain.Features.PaidHours.ValueObjects;
using ParkingTracker.Domain.Features.Sectors.ValueObjects;
using ParkingTracker.Domain.Features.Sectors.ValueObjects.HouseNumbers;
using ParkingTracker.Domain.Features.Sectors.ValueObjects.Municipalities;
using ParkingTracker.Domain.Features.Sectors.ValueObjects.SectorParts;
using ParkingTracker.Domain.Features.Shared.Services.Geo;
using ParkingTracker.Domain.Features.Shared.ValueObjects;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Mercator;
using ParkingTracker.Domain.Features.VehicleCatalogue.ValueObjects;
using ParkingTracker.Domain.Features.Zones.ValueObjects;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Addresses;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Mailles;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Surfaces;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Works;
using ParkingTracker.Persistence.EntityFrameworkCore;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.Shared.Database;

namespace ParkingTracker.Api.E2E.Tests.Features.ParkingData;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Publishes sample datasets into a migrated test database the way a refresh job does, through the public ports of the
///              persistence layer on the owner connection: a staged snapshot, its rows copied in, and the publication on the coverage
///              area at a chosen moment. The API under test then reads them as the less-privileged role.
/// </summary>
public sealed class ParkingDataSeeder : IAsyncDisposable
{
	#region Static Instances
	/// <summary>
	/// A position inside the box of <see cref="Box"/>.
	/// </summary>
	public static readonly GeoPoint Inside = new(50.85, 4.35);

	/// <summary>
	/// A position outside the box of <see cref="Box"/> but inside Brussels.
	/// </summary>
	public static readonly GeoPoint Outside = new(50.90, 4.45);
	#endregion

	#region Constants
	/// <summary>
	/// A bounding box text around <see cref="Inside"/>.
	/// </summary>
	public const string Box = "4.34,50.84,4.36,50.86";
	#endregion

	#region Fields
	/// <summary>
	/// The container of the ports on the owner connection.
	/// </summary>
	private readonly ServiceProvider provider;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="ParkingDataSeeder"/> class.
	/// </summary>
	/// <param name="ownerConnectionString">The connection string of the owner role of the migrated database.</param>
	public ParkingDataSeeder(string ownerConnectionString)
	{
		var services = new ServiceCollection();
		_ = services.AddLogging();
		_ = services.AddParkingDataPersistence(ownerConnectionString);
		provider = services.BuildServiceProvider();
	}
	#endregion

	#region Public Methods
	/// <summary>
	/// Publishes one street surface at <see cref="Inside"/> and one at <see cref="Outside"/> for the zones of an area.
	/// </summary>
	/// <param name="area">The area code.</param>
	/// <param name="verifiedAt">When the dataset was verified.</param>
	/// <returns>A task that completes when the dataset is published.</returns>
	public Task PublishZonesAsync(string area, DateTimeOffset verifiedAt)
	{
		return PublishAsync(area, SourceKind.Zones, verifiedAt, (stager, id) => stager.StageZoneSurfacesAsync(id, Stream(Zone("in", Inside), Zone("out", Outside))));
	}

	/// <summary>
	/// Publishes two street surfaces with different names, both inside the box, for the zones of an area.
	/// </summary>
	/// <param name="area">The area code.</param>
	/// <param name="verifiedAt">When the dataset was verified.</param>
	/// <returns>A task that completes when the dataset is published.</returns>
	public Task PublishTwoZonesInTheBoxAsync(string area, DateTimeOffset verifiedAt)
	{
		var north = new GeoPoint(Inside.Latitude + 0.003, Inside.Longitude);
		return PublishAsync(area, SourceKind.Zones, verifiedAt, (stager, id) => stager.StageZoneSurfacesAsync(id, Stream(Zone("in", Inside), Zone("north", north))));
	}

	/// <summary>
	/// Builds and stores the street segments of the published zones, as the segment job does, and returns their keys.
	/// </summary>
	/// <returns>A task with the keys of the segments, in the order of their streets.</returns>
	public async Task<IReadOnlyList<string>> BuildSegmentsAsync()
	{
		var scope = provider.CreateAsyncScope();
		await using (scope.ConfigureAwait(false))
		{
			var store = scope.ServiceProvider.GetRequiredService<IAvailabilitySegmentStore>();
			var areas = await store.ReadPublishedZoneSurfacesAsync(null, CancellationToken.None).ConfigureAwait(false);
			var produced = areas.SelectMany(area => SegmentBuilder.Build(area.AreaCode, area.Surfaces, [])).ToList();
			var today = DateOnly.FromDateTime(DateTime.UtcNow);
			_ = await store.ApplyAsync(new SegmentChanges(produced, [.. areas.Select(area => area.AreaCode)], today, today.AddDays(-30)), CancellationToken.None).ConfigureAwait(false);
			return [.. produced.Select(segment => segment.Key)];
		}
	}

	/// <summary>
	/// Gives every stored segment another key, as a rebuild that moved the blocks would, without a new snapshot.
	/// </summary>
	/// <returns>A task that completes when the keys are changed.</returns>
	public async Task ReplaceSegmentKeysAsync()
	{
		var scope = provider.CreateAsyncScope();
		await using (scope.ConfigureAwait(false))
		{
			var context = scope.ServiceProvider.GetRequiredService<ParkingDataDbContext>();
			_ = await context.Database.ExecuteSqlAsync($"UPDATE availability_segments SET segment_key = 'f' || substr(segment_key, 2)").ConfigureAwait(false);
		}
	}

	/// <summary>
	/// Publishes one space inside and one outside the box.
	/// </summary>
	/// <param name="area">The area code.</param>
	/// <param name="verifiedAt">When the dataset was verified.</param>
	/// <returns>A task that completes when the dataset is published.</returns>
	public Task PublishSpacesAsync(string area, DateTimeOffset verifiedAt)
	{
		return PublishAsync(area, SourceKind.Spaces, verifiedAt, (stager, id) => stager.StageReservedSpacesAsync(id, Stream(new ReservedSpace(Inside, 4), new ReservedSpace(Outside, 9))));
	}

	/// <summary>
	/// Publishes a number of street surfaces, all inside the box, as the zones of an area.
	/// </summary>
	/// <param name="area">The area code.</param>
	/// <param name="count">How many surfaces.</param>
	/// <param name="verifiedAt">When the dataset was verified.</param>
	/// <returns>A task that completes when the dataset is published.</returns>
	public Task PublishManyZonesAsync(string area, int count, DateTimeOffset verifiedAt)
	{
		return PublishAsync(area, SourceKind.Zones, verifiedAt, (stager, id) => stager.StageZoneSurfacesAsync(id, Generate(count, index => Zone($"z{index}", Inside))));
	}

	/// <summary>
	/// Publishes a number of spaces, all inside the box.
	/// </summary>
	/// <param name="area">The area code.</param>
	/// <param name="count">How many spaces.</param>
	/// <param name="verifiedAt">When the dataset was verified.</param>
	/// <returns>A task that completes when the dataset is published.</returns>
	public Task PublishManySpacesAsync(string area, int count, DateTimeOffset verifiedAt)
	{
		return PublishAsync(area, SourceKind.Spaces, verifiedAt, (stager, id) => stager.StageReservedSpacesAsync(id, Generate(count, _ => new ReservedSpace(Inside, 4))));
	}

	/// <summary>
	/// Publishes mailles with the zone codes A1 (twice) and B2.
	/// </summary>
	/// <param name="area">The area code.</param>
	/// <param name="verifiedAt">When the dataset was verified.</param>
	/// <returns>A task that completes when the dataset is published.</returns>
	public Task PublishMaillesAsync(string area, DateTimeOffset verifiedAt)
	{
		return PublishAsync(area, SourceKind.Mailles, verifiedAt, (stager, id) => stager.StageSectorMaillesAsync(
			id,
			Stream(new SectorMaille("B2", "Maille B", Square(Inside)), new SectorMaille("A1", "Maille A", Square(Inside)), new SectorMaille("A1", "Maille A bis", Square(Outside)))));
	}

	/// <summary>
	/// Publishes one address point inside the box.
	/// </summary>
	/// <param name="area">The area code.</param>
	/// <param name="verifiedAt">When the dataset was verified.</param>
	/// <returns>A task that completes when the dataset is published.</returns>
	public Task PublishAddressPointsAsync(string area, DateTimeOffset verifiedAt)
	{
		return PublishAsync(area, SourceKind.AddressPoints, verifiedAt, (stager, id) => stager.StageAddressPointsAsync(id, Stream(new AddressPoint("Rue de la Loi", new HouseNumber(16, string.Empty), WebMercator.ToMercator(Inside)))));
	}

	/// <summary>
	/// Publishes the municipality outlines of the region for the given areas. Test data, not the real outlines: every given area gets
	/// the same rectangle, the whole envelope of Brussels, so a box touches all the given areas and none other, whatever its position.
	/// </summary>
	/// <param name="verifiedAt">When the dataset was verified.</param>
	/// <param name="areas">The codes of the areas whose outline the box touches.</param>
	/// <returns>A task that completes when the dataset is published.</returns>
	public Task PublishOutlinesAsync(DateTimeOffset verifiedAt, params string[] areas)
	{
		ArgumentNullException.ThrowIfNull(areas);
		var southWest = WebMercator.ToMercator(new GeoPoint(50.74, 4.22));
		var northEast = WebMercator.ToMercator(new GeoPoint(50.94, 4.50));
		MercatorPoint[] ring = [southWest, new(northEast.X, southWest.Y), northEast, new(southWest.X, northEast.Y), southWest];
		var outlines = areas.Select(area => new AreaOutline(AreaCode.Create(area).Value, "21000", area, area, new SurfaceShape([[ring]]))).ToArray();
		return PublishAsync(AreaCode.RegionValue, SourceKind.AreaOutlines, verifiedAt, (stager, id) => stager.StageAreaOutlinesAsync(id, Stream(outlines)));
	}

	/// <summary>
	/// Publishes the rules of the region: A1 replaced on 2026-11-01 by a new rule, and B2.
	/// </summary>
	/// <param name="verifiedAt">When the dataset was verified.</param>
	/// <returns>A task that completes when the dataset is published.</returns>
	public Task PublishRulesAsync(DateTimeOffset verifiedAt)
	{
		return PublishAsync(
			AreaCode.RegionValue,
			SourceKind.Rules,
			verifiedAt,
			(stager, id) => stager.StageParkingRulesAsync(id, Stream(Rule("A1", "old", null, "2026-11-01T00:00:00.000Z"), Rule("A1", "new", "2026-11-01T00:00:00.000Z", null), Rule("B2", "only", null, null))));
	}

	/// <summary>
	/// Publishes the works of the region: a roadwork around the box that runs until 2099 and one that ended in 2020.
	/// </summary>
	/// <param name="verifiedAt">When the dataset was verified.</param>
	/// <returns>A task that completes when the dataset is published.</returns>
	public Task PublishWorksAsync(DateTimeOffset verifiedAt)
	{
		return PublishAsync(
			AreaCode.RegionValue,
			SourceKind.Works,
			verifiedAt,
			(stager, id) => stager.StageWorksAsync(
				id,
				Stream(
					new WorkEntry(new WorkItem(WorkKind.Works, [Inside], null, "Resurfacing", "Rue 1", null), "2020-01-01", "2099-12-31"),
					new WorkEntry(new WorkItem(WorkKind.Works, [Inside], null, "Old works", "Rue 2", null), "2019-01-01", "2020-01-31"))));
	}

	/// <summary>
	/// Publishes one car park inside the box and one charging point inside the box in the region.
	/// </summary>
	/// <param name="verifiedAt">When the datasets were verified.</param>
	/// <returns>A task that completes when the datasets are published.</returns>
	public async Task PublishMapLayersAsync(DateTimeOffset verifiedAt)
	{
		await PublishAsync(AreaCode.RegionValue, SourceKind.CarParks, verifiedAt, (stager, id) => stager.StageCarParksAsync(id, Stream(new CarPark(Inside, "Parking Centre", "Rue 1", "250", null, "Operator", null, null)))).ConfigureAwait(false);
		await PublishAsync(AreaCode.RegionValue, SourceKind.Chargers, verifiedAt, (stager, id) => stager.StageChargingPointsAsync(id, Stream(new ChargingPoint(Inside, "Operator", "2", "22 kW", "Type 2", "AC")))).ConfigureAwait(false);
	}

	/// <summary>
	/// Publishes the City sectors of the region (none of them: only the freshness of the source matters to the callers).
	/// </summary>
	/// <param name="verifiedAt">When the dataset was verified.</param>
	/// <returns>A task that completes when the dataset is published.</returns>
	public Task PublishCitySectorsAsync(DateTimeOffset verifiedAt)
	{
		return PublishAsync(AreaCode.RegionValue, SourceKind.CitySectors, verifiedAt, (stager, id) => stager.StageCitySectorsAsync(id, Stream<SectorDefinition>()));
	}

	/// <summary>
	/// Publishes the car models of the region (none of them: only the freshness of the source matters to the callers).
	/// </summary>
	/// <param name="verifiedAt">When the dataset was verified.</param>
	/// <returns>A task that completes when the dataset is published.</returns>
	public Task PublishVehicleModelsAsync(DateTimeOffset verifiedAt)
	{
		return PublishAsync(AreaCode.RegionValue, SourceKind.VehicleModels, verifiedAt, (stager, id) => stager.StageVehicleModelsAsync(id, Stream<VehicleModelEntry>()));
	}

	/// <summary>
	/// Publishes one official document fingerprint for the City of Brussels.
	/// </summary>
	/// <param name="verifiedAt">When the dataset was verified.</param>
	/// <returns>A task that completes when the dataset is published.</returns>
	public Task PublishDocumentsAsync(DateTimeOffset verifiedAt)
	{
		return PublishAsync(
			CoverageArea.CityOfBrusselsCode,
			SourceKind.CityDocuments,
			verifiedAt,
			(stager, id) => stager.StageOfficialDocumentsAsync(id, Stream(new SourceFingerprint("https://example.test/list.pdf", "\"tag\"", 1024, "Tue, 01 Dec 2026 10:00:00 GMT", new string('a', 64)))));
	}

	/// <summary>
	/// Stages a snapshot, copies its rows in and publishes it on the area, each step in a scope of its own like a job does.
	/// </summary>
	/// <param name="areaCode">The area code.</param>
	/// <param name="source">The source.</param>
	/// <param name="verifiedAt">When the dataset was verified.</param>
	/// <param name="stage">Copies the rows into the snapshot.</param>
	/// <returns>A task that completes when the dataset is published.</returns>
	public async Task PublishAsync(string areaCode, SourceKind source, DateTimeOffset verifiedAt, Func<ISnapshotRowStager, DatasetSnapshotId, Task<StagedRows>> stage)
	{
		var code = AreaCode.Create(areaCode).Value;
		var snapshot = DatasetSnapshot.Stage(code, source, ContentHash.Compute(Guid.NewGuid().ToByteArray()), 100, verifiedAt).Value;
		using (var staging = provider.CreateScope())
		{
			await staging.ServiceProvider.GetRequiredService<IDatasetSnapshotRepository>().AddAsync(snapshot).ConfigureAwait(false);
			await staging.ServiceProvider.GetRequiredService<ParkingDataDbContext>().SaveChangesAsync().ConfigureAwait(false);
		}

		using (var copying = provider.CreateScope())
		{
			_ = await stage(copying.ServiceProvider.GetRequiredService<ISnapshotRowStager>(), snapshot.Id).ConfigureAwait(false);
		}

		using var publishing = provider.CreateScope();
		var areas = publishing.ServiceProvider.GetRequiredService<ICoverageAreaRepository>();
		var area = await areas.FindByCodeAsync(code).ConfigureAwait(false);
		if (area is null)
		{
			area = CoverageArea.Create(code, code.IsRegion ? AreaKind.Region : AreaKind.Municipality).Value;
			await areas.AddAsync(area).ConfigureAwait(false);
		}

		area.PublishDataset(source, snapshot.Id, snapshot.RowCount, snapshot.ContentHash, PublicationGuard.Default, verifiedAt).IsSuccess.Should().BeTrue();
		await publishing.ServiceProvider.GetRequiredService<ParkingDataDbContext>().SaveChangesAsync().ConfigureAwait(false);
	}
	#endregion

	#region IAsyncDisposable Implementation
	/// <inheritdoc />
	public ValueTask DisposeAsync()
	{
		return provider.DisposeAsync();
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Streams items one at a time, yielding to the scheduler between them, as a paged fetch would.
	/// </summary>
	/// <typeparam name="T">The item type.</typeparam>
	/// <param name="items">The items.</param>
	/// <returns>The stream.</returns>
	private static async IAsyncEnumerable<T> Stream<T>(params T[] items)
	{
		foreach (var item in items)
		{
			await Task.Yield();
			yield return item;
		}
	}

	/// <summary>
	/// Streams a number of generated items, yielding to the scheduler now and then, as a paged fetch would.
	/// </summary>
	/// <typeparam name="T">The item type.</typeparam>
	/// <param name="count">How many items.</param>
	/// <param name="make">Makes the item of an index.</param>
	/// <returns>The stream.</returns>
	private static async IAsyncEnumerable<T> Generate<T>(int count, Func<int, T> make)
	{
		for (var index = 0; index < count; index++)
		{
			if (index % 500 == 0)
			{
				await Task.Yield();
			}

			yield return make(index);
		}
	}

	/// <summary>
	/// Makes a square surface of 200 metres around a position.
	/// </summary>
	/// <param name="center">The centre.</param>
	/// <returns>The surface.</returns>
	private static SurfaceShape Square(GeoPoint center)
	{
		var middle = WebMercator.ToMercator(center);
		MercatorPoint[] ring =
		[
			new(middle.X - 100, middle.Y - 100),
			new(middle.X + 100, middle.Y - 100),
			new(middle.X + 100, middle.Y + 100),
			new(middle.X - 100, middle.Y + 100),
			new(middle.X - 100, middle.Y - 100),
		];
		return new SurfaceShape([[ring]]);
	}

	/// <summary>
	/// Makes a street surface.
	/// </summary>
	/// <param name="id">The identifier upstream gave.</param>
	/// <param name="center">The centre.</param>
	/// <returns>The surface.</returns>
	private static ZoneSurface Zone(string id, GeoPoint center) => new(id, $"Zone {id}", $"Zone {id} NL", "Bruxelles", 3, "A1", Square(center));

	/// <summary>
	/// Makes a stored parking rule.
	/// </summary>
	/// <param name="code">The zone code.</param>
	/// <param name="name">The name of the rule.</param>
	/// <param name="activeFrom">The text of when it becomes active.</param>
	/// <param name="disabledOn">The text of when it is disabled.</param>
	/// <returns>The entry.</returns>
	private static ParkingRuleEntry Rule(string code, string name, string? activeFrom, string? disabledOn)
	{
		var rule = new ParkingRule(ZoneType.Payable, name, new HashSet<DayOfWeek> { DayOfWeek.Tuesday, DayOfWeek.Monday }, "09:00", "18:00", true, 2.50m, 30, 120, null);
		return new ParkingRuleEntry(code, rule, activeFrom, disabledOn);
	}
	#endregion
}
