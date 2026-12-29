using System.Text.Json;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Models;
using ParkingTracker.Domain.Features.LowEmissionZones.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.Aggregates;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.DatasetSnapshots.Aggregates;
using ParkingTracker.Domain.Features.Sectors.ValueObjects.Municipalities;
using ParkingTracker.Domain.Features.Sectors.ValueObjects.SectorParts;
using ParkingTracker.Domain.Features.VehicleCatalogue.ValueObjects;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.CoverageAreas;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots;
using ParkingTracker.Persistence.EntityFrameworkCore.Seeding;
using ParkingTracker.Persistence.EntityFrameworkCore.Tests.Features.Shared.Database;
using ParkingTracker.Testing.PostgreSql;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Tests.Features.DatasetSnapshots;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Tests that the reference data seed files survive the row tables on a real PostGIS server (ADR-0043): staged,
///              published and read back, the rows equal the files: the same ids in the same order, the same number of street rows in
///              every sector, the same SHA-256 of every City document and the same tolerance agreements. The files are counted here
///              straight from their JSON, not through the reader the seeder uses, so a mistake of that reader cannot hide.
/// </summary>
[Collection(PostgisServerGroup.Name)]
public sealed class ReferenceDataSeedRowsTests
{
	#region Fields
	/// <summary>
	/// The shared server.
	/// </summary>
	private readonly PostgisServer server;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="ReferenceDataSeedRowsTests"/> class.
	/// </summary>
	/// <param name="server">The shared server.</param>
	public ReferenceDataSeedRowsTests(PostgisServer server)
	{
		this.server = server;
	}
	#endregion

	#region Seed Tests
	/// <summary>
	/// Verifies that the published City sectors equal the file: ids in file order, street rows per sector, and the SHA-256 and size
	/// of every City document.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task CitySectors_SeededAndPublished_ShouldEqualTheFile()
	{
		var read = await SeedAndReadAsync();
		using var file = ReadSeedFile("city-sectors.json");
		var expected = file.RootElement.EnumerateObject().ToList();

		read.CitySectors.Rows.Select(sector => sector.Id).Should().Equal(expected.Select(sector => sector.Value.GetProperty("id").GetString()));
		foreach (var sector in read.CitySectors.Rows)
		{
			var fromFile = file.RootElement.GetProperty(sector.Id);
			sector.Streets.Should().HaveCount(fromFile.GetProperty("streets").GetArrayLength(), sector.Id);
			sector.Sources.Select(source => (source.Url, source.Sha256, source.Length))
				.Should().Equal(fromFile.GetProperty("sources").EnumerateArray().Select(source => (source.GetProperty("url").GetString()!, source.GetProperty("sha256").GetString()!, source.GetProperty("length").GetInt64())), sector.Id);
		}

		read.CitySectors.Rows.SelectMany(sector => sector.Sources).Select(source => source.Sha256).Distinct(StringComparer.Ordinal).Should().HaveCount(10);
	}

	/// <summary>
	/// Verifies that the published tolerance sectors equal the file: the street rows, the bounds, the documents and the street rows of
	/// every tolerance agreement.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ToleranceSectors_SeededAndPublished_ShouldEqualTheFile()
	{
		var read = await SeedAndReadAsync();
		using var file = ReadSeedFile("tolerance-sectors.json");

		read.ToleranceSectors.Rows.Select(sector => sector.Id).Should().Equal(file.RootElement.EnumerateObject().Select(sector => sector.Name));
		foreach (var sector in read.ToleranceSectors.Rows)
		{
			var fromFile = file.RootElement.GetProperty(sector.Id);
			sector.Streets.Should().HaveCount(fromFile.GetProperty("streets").GetArrayLength(), sector.Id);
			sector.Sources.Select(source => source.Sha256).Should().Equal(fromFile.GetProperty("sources").EnumerateArray().Select(source => source.GetProperty("sha256").GetString()), sector.Id);
			sector.Tolerances.Select(tolerance => (tolerance.Code, tolerance.Streets.Count))
				.Should().Equal(fromFile.GetProperty("tolerances").EnumerateArray().Select(tolerance => (tolerance.GetProperty("code").GetString()!, tolerance.GetProperty("streets").GetArrayLength())), sector.Id);
			var area = fromFile.GetProperty("area").EnumerateArray().Select(bound => bound.GetDouble()).ToArray();
			sector.Area.Should().Be(new SectorArea(area[0], area[1], area[2], area[3]));
		}
	}

	/// <summary>
	/// Verifies that the published municipalities equal the file: nineteen in file order, with their kind, prefixes and tolerance codes.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Municipalities_SeededAndPublished_ShouldEqualTheFile()
	{
		var read = await SeedAndReadAsync();
		using var file = ReadSeedFile("municipalities.json");
		var expected = file.RootElement.EnumerateArray().ToList();

		read.Municipalities.Rows.Should().HaveCount(19).And.HaveCount(expected.Count);
		read.Municipalities.Rows.Select(municipality => municipality.Id).Should().Equal(expected.Select(municipality => municipality.GetProperty("id").GetString()));
		read.Municipalities.Rows.Select(municipality => municipality.Kind.ToString().ToLowerInvariant()).Should().Equal(expected.Select(municipality => municipality.GetProperty("kind").GetString()));
		read.Municipalities.Rows.Select(municipality => municipality.Prefixes.Count).Should().Equal(expected.Select(municipality => municipality.TryGetProperty("prefixes", out var prefixes) ? prefixes.GetArrayLength() : 0));
		read.Municipalities.Rows.Select(municipality => municipality.Lims.Count).Should().Equal(expected.Select(municipality => municipality.TryGetProperty("lim", out var lims) ? lims.GetArrayLength() : 0));
	}

	/// <summary>
	/// Verifies that the published vehicle makes equal the file: the same codes, names and aliases in file order, which is the order
	/// the screens show them in, and that "other" is not among them.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task VehicleMakes_SeededAndPublished_ShouldEqualTheFile()
	{
		var read = await SeedAndReadAsync();
		using var file = ReadSeedFile("vehicle-makes.json");
		var expected = file.RootElement.GetProperty("makes").EnumerateArray().ToList();

		read.VehicleMakes.Rows.Should().HaveCount(expected.Count);
		read.VehicleMakes.Rows.Select(make => make.Code).Should().Equal(expected.Select(make => make.GetProperty("code").GetString())).And.NotContain("other");
		read.VehicleMakes.Rows.Select(make => make.Name).Should().Equal(expected.Select(make => make.GetProperty("name").GetString()));
		read.VehicleMakes.Rows.Select(make => string.Join('|', make.Aliases)).Should().Equal(expected.Select(make => string.Join('|', make.GetProperty("aliases").EnumerateArray().Select(alias => alias.GetString()))));
		read.VehicleMakes.Sources.Should().ContainSingle();
	}

	/// <summary>
	/// Verifies that the published low-emission zone rules read back as the seed holds them.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task LowEmissionZoneRules_SeededAndPublished_ShouldEqualTheFile()
	{
		var read = await SeedAndReadAsync();

		read.LowEmissionZoneRules.Rows.Should().Equal(ReferenceSeedReader.ReadLowEmissionZoneRules());
		read.LowEmissionZoneRules.Sources.Should().ContainSingle();
	}

	/// <summary>
	/// Verifies that a changed last day or read day of the rules gives another hash, so the publication sees a new dataset.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task LowEmissionZoneRules_Changed_ShouldHashDifferently()
	{
		var connection = await ParkingDataTestSupport.CreateMigratedDatabaseAsync(server);
		var rows = ReferenceSeedReader.ReadLowEmissionZoneRules();
		var last = rows[^1];
		var rule = last.Rule with { LastAllowedDay = last.Rule.LastAllowedDay!.Value.AddDays(1) };

		var first = await StageRulesAsync(connection, 1, rows);
		var second = await StageRulesAsync(connection, 2, rows);
		var laterDay = await StageRulesAsync(connection, 3, [.. rows.Take(rows.Count - 1), last with { Rule = rule }]);
		var readLater = await StageRulesAsync(connection, 4, [.. rows.Take(rows.Count - 1), last with { ReadOn = last.ReadOn.AddDays(1) }]);

		second.Should().Be(first);
		laterDay.ContentHash.Should().NotBe(first.ContentHash);
		readLater.ContentHash.Should().NotBe(first.ContentHash);
	}

	/// <summary>
	/// Verifies that the same seed staged twice gives the same count and hash, and that a changed row gives another hash, which is
	/// what lets the publication tell an unchanged dataset from a new one.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task CitySectors_StagedTwice_ShouldHashByContent()
	{
		var connection = await ParkingDataTestSupport.CreateMigratedDatabaseAsync(server);
		var rows = ReferenceSeedReader.ReadCitySectors();

		var first = await StageCitySectorsAsync(connection, 1, rows);
		var second = await StageCitySectorsAsync(connection, 2, rows);
		var changed = await StageCitySectorsAsync(connection, 3, [.. rows.Take(rows.Count - 1), rows[^1] with { Name = rows[^1].Name + "!" }]);

		first.RowCount.Should().Be(10);
		second.Should().Be(first);
		changed.ContentHash.Should().NotBe(first.ContentHash);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Stages low-emission zone rules into a new snapshot.
	/// </summary>
	/// <param name="connection">The connection string.</param>
	/// <param name="seed">A number that makes the snapshot differ from another's.</param>
	/// <param name="rows">The rows.</param>
	/// <returns>The staged rows.</returns>
	private static async Task<StagedRows> StageRulesAsync(string connection, byte seed, IReadOnlyList<LowEmissionRuleEntry> rows)
	{
		var snapshot = await ParkingDataTestSupport.SaveStagedSnapshotAsync(connection, SourceKind.LowEmissionZoneRules, seed, AreaCode.Region).ConfigureAwait(false);
		using var context = ParkingDataTestSupport.CreateContext(connection);
		return await new SnapshotRowStager(context).StageLowEmissionZoneRulesAsync(snapshot.Id, ParkingDataRows.Stream(rows)).ConfigureAwait(false);
	}

	/// <summary>
	/// Reads an embedded seed file straight from its JSON.
	/// </summary>
	/// <param name="name">The file name.</param>
	/// <returns>The parsed document.</returns>
	private static JsonDocument ReadSeedFile(string name)
	{
		using var stream = typeof(ReferenceSeedReader).Assembly.GetManifestResourceStream("ParkingTracker.Persistence.Seeding." + name)!; // the test fails with a clear error when the file is not embedded
		return JsonDocument.Parse(stream);
	}

	/// <summary>
	/// Stages the City sectors seed into a new snapshot of the region.
	/// </summary>
	/// <param name="connection">The connection string.</param>
	/// <param name="seed">A number that makes the snapshot differ from another's.</param>
	/// <param name="rows">The sectors to stage.</param>
	/// <returns>The row count and hash.</returns>
	private static async Task<StagedRows> StageCitySectorsAsync(string connection, byte seed, IReadOnlyList<SectorDefinition> rows)
	{
		var snapshot = await ParkingDataTestSupport.SaveStagedSnapshotAsync(connection, SourceKind.CitySectors, seed, AreaCode.Region).ConfigureAwait(false);
		using var context = ParkingDataTestSupport.CreateContext(connection);
		return await new SnapshotRowStager(context).StageCitySectorsAsync(snapshot.Id, ParkingDataRows.Stream(rows)).ConfigureAwait(false);
	}

	/// <summary>
	/// Stages the four seed files into snapshots of the region, publishes them and reads the four sources back.
	/// </summary>
	/// <returns>The four published sources.</returns>
	private async Task<SeedRead> SeedAndReadAsync()
	{
		var connection = await ParkingDataTestSupport.CreateMigratedDatabaseAsync(server).ConfigureAwait(false);
		var area = CoverageArea.Create(AreaCode.Region, AreaKind.Region).Value;
		await StageAndPublishAsync(connection, area, SourceKind.Municipalities, 1, (stager, id) => stager.StageMunicipalitiesAsync(id, ParkingDataRows.Stream(ReferenceSeedReader.ReadMunicipalities()))).ConfigureAwait(false);
		await StageAndPublishAsync(connection, area, SourceKind.CitySectors, 2, (stager, id) => stager.StageCitySectorsAsync(id, ParkingDataRows.Stream(ReferenceSeedReader.ReadCitySectors()))).ConfigureAwait(false);
		await StageAndPublishAsync(connection, area, SourceKind.ToleranceSectors, 3, (stager, id) => stager.StageToleranceSectorsAsync(id, ParkingDataRows.Stream(ReferenceSeedReader.ReadToleranceSectors()))).ConfigureAwait(false);
		await StageAndPublishAsync(connection, area, SourceKind.VehicleMakes, 4, (stager, id) => stager.StageVehicleMakesAsync(id, ParkingDataRows.Stream(ReferenceSeedReader.ReadVehicleMakes()))).ConfigureAwait(false);
		await StageAndPublishAsync(connection, area, SourceKind.LowEmissionZoneRules, 5, (stager, id) => stager.StageLowEmissionZoneRulesAsync(id, ParkingDataRows.Stream(ReferenceSeedReader.ReadLowEmissionZoneRules()))).ConfigureAwait(false);
		using (var save = ParkingDataTestSupport.CreateContext(connection))
		{
			await new CoverageAreaRepository(save).AddAsync(area).ConfigureAwait(false);
			await save.SaveChangesAsync().ConfigureAwait(false);
		}

		using var context = ParkingDataTestSupport.CreateContext(connection);
		var reader = new PublishedDataReader(context);
		var query = new DataQuery(AreaCode.Region);
		var municipalities = await reader.ReadMunicipalitiesAsync(query).ConfigureAwait(false);
		var citySectors = await reader.ReadCitySectorsAsync(query).ConfigureAwait(false);
		var toleranceSectors = await reader.ReadToleranceSectorsAsync(query).ConfigureAwait(false);
		var vehicleMakes = await reader.ReadVehicleMakesAsync(query).ConfigureAwait(false);
		var zoneRules = await reader.ReadLowEmissionZoneRulesAsync(query).ConfigureAwait(false);
		return new SeedRead(municipalities, citySectors, toleranceSectors, vehicleMakes, zoneRules);
	}

	/// <summary>
	/// Stages one seed into a new snapshot and publishes it on the region.
	/// </summary>
	/// <param name="connection">The connection string.</param>
	/// <param name="area">The region, not saved yet.</param>
	/// <param name="source">The source.</param>
	/// <param name="seed">A number that makes the snapshot differ from another's.</param>
	/// <param name="stage">Calls the stager method of the source.</param>
	/// <returns>A task that completes when the dataset is offered to the region.</returns>
	private static async Task StageAndPublishAsync(string connection, CoverageArea area, SourceKind source, byte seed, Func<SnapshotRowStager, DatasetSnapshotId, Task<StagedRows>> stage)
	{
		var snapshot = await ParkingDataTestSupport.SaveStagedSnapshotAsync(connection, source, seed, AreaCode.Region).ConfigureAwait(false);
		using var context = ParkingDataTestSupport.CreateContext(connection);
		var staged = await stage(new SnapshotRowStager(context), snapshot.Id).ConfigureAwait(false);
		area.PublishDataset(source, snapshot.Id, staged.RowCount, staged.ContentHash, PublicationGuard.Default, ParkingDataTestSupport.Start).IsSuccess.Should().BeTrue();
	}
	#endregion

	#region Nested Types
	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : The five reference sources as the published reader gave them back.
	/// </summary>
	/// <param name="Municipalities">The municipalities.</param>
	/// <param name="CitySectors">The City sectors.</param>
	/// <param name="ToleranceSectors">The tolerance sectors.</param>
	/// <param name="VehicleMakes">The curated vehicle makes.</param>
	/// <param name="LowEmissionZoneRules">The low-emission zone rules.</param>
	private sealed record SeedRead(
		PublishedRows<Municipality> Municipalities,
		PublishedRows<SectorDefinition> CitySectors,
		PublishedRows<SectorDefinition> ToleranceSectors,
		PublishedRows<VehicleMakeEntry> VehicleMakes,
		PublishedRows<LowEmissionRuleEntry> LowEmissionZoneRules);
	#endregion
}
