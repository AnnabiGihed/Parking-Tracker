using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using ParkingTracker.Domain.Features.Sectors.ValueObjects;
using ParkingTracker.Domain.Features.Sectors.ValueObjects.SectorParts;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.Shared.Database;
using ParkingTracker.Persistence.EntityFrameworkCore.Seeding;
using ParkingTracker.Testing.PostgreSql;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Tests.Features.Shared.Database;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Tests for the data migration RecordBorderAgreementCheck on a real PostGIS server: it adds the border agreement of the
///              sector Louise to the published City documents, keeps the moment the other ten were last checked (ADR-0047), stores the
///              hash the next check computes for the same documents, and leaves any other dataset alone.
/// </summary>
[Collection(PostgisServerGroup.Name)]
public sealed class BorderAgreementCheckMigrationTests
{
	#region Constants
	/// <summary>
	/// The table of the fingerprints, which starts their content hash.
	/// </summary>
	private const string DocumentsTable = "official_documents";

	/// <summary>
	/// Describes the published City documents: the number of rows, the hash, the moment of the check and the last failure.
	/// </summary>
	private const string PublishedDatasetSql = "SELECT \"RowCount\" || '|' || \"ContentHash\" || '|' || to_char(\"VerifiedAtUtc\" AT TIME ZONE 'UTC', 'YYYY-MM-DD HH24:MI:SS') || '|' || \"LastFailureCode\" AS \"Value\" FROM published_datasets";
	#endregion

	#region Static Instances
	/// <summary>
	/// The last succeeded check of the ten street lists.
	/// </summary>
	private static readonly DateTime LastCheck = new(2026, 12, 16, 17, 20, 11, DateTimeKind.Utc);
	#endregion

	#region Fields
	/// <summary>
	/// The shared server.
	/// </summary>
	private readonly PostgisServer server;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="BorderAgreementCheckMigrationTests"/> class.
	/// </summary>
	/// <param name="server">The shared server.</param>
	public BorderAgreementCheckMigrationTests(PostgisServer server)
	{
		this.server = server;
	}
	#endregion

	#region Migration Tests
	/// <summary>
	/// Verifies that the published street lists gain the border agreement as a new snapshot, in the order and with the hash of the next
	/// check, that the old snapshot is superseded, and that the moment of the last check does not move.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task RecordBorderAgreementCheck_WithTheTenStreetListsPublished_ShouldAddTheAgreementAndKeepTheLastCheck()
	{
		await using var context = await CreatePreviousDatabaseAsync();
		var streetLists = ReadStreetLists();
		await PublishAsync(context, streetLists);

		await context.Database.MigrateAsync();

		var expected = ReadAllDocuments();
		var rows = await context.Database.SqlQueryRaw<string>("SELECT d.\"Url\" || '|' || d.\"ETag\" || '|' || d.\"Length\" || '|' || d.\"LastModified\" || '|' || d.\"Sha256\" AS \"Value\" FROM official_documents d JOIN published_datasets p ON p.\"SnapshotId\" = d.\"SnapshotId\" ORDER BY d.\"Ordinal\"").ToListAsync();
		rows.Should().Equal(expected.Select(document => $"{document.Url}|{document.ETag}|{document.Length}|{document.LastModified}|{document.Sha256}"));
		(await context.Database.SqlQueryRaw<string>(PublishedDatasetSql).ToListAsync()).Should().Equal($"11|{HashOf(expected)}|2026-12-16 17:20:11|City.Timeout");
		var snapshots = await context.Database.SqlQueryRaw<string>("SELECT \"Status\" || '|' || \"RowCount\" || '|' || \"ContentHash\" AS \"Value\" FROM dataset_snapshots").ToListAsync();
		snapshots.Should().BeEquivalentTo($"Superseded|10|{HashOf(streetLists)}", $"Published|11|{HashOf(expected)}");
	}

	/// <summary>
	/// Verifies that a dataset with other documents, which a later check published, is left as it is.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task RecordBorderAgreementCheck_WithOtherDocumentsPublished_ShouldChangeNothing()
	{
		await using var context = await CreatePreviousDatabaseAsync();
		var changed = ReadStreetLists().Select(document => document with { Sha256 = new string('a', 64) }).ToList();
		await PublishAsync(context, changed);

		await context.Database.MigrateAsync();

		(await context.Database.SqlQueryRaw<string>(PublishedDatasetSql).ToListAsync()).Should().Equal($"10|{HashOf(changed)}|2026-12-16 17:20:11|City.Timeout");
		(await context.Database.SqlQueryRaw<long>("SELECT count(*) AS \"Value\" FROM official_documents").ToListAsync()).Should().Equal(changed.Count);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Makes a database at the migration before the one under test.
	/// </summary>
	/// <returns>The context on the database.</returns>
	private async Task<ParkingDataDbContext> CreatePreviousDatabaseAsync()
	{
		var database = await server.CreateEmptyDatabaseAsync().ConfigureAwait(false);
		var context = ParkingDataTestSupport.CreateContext(database.AdminConnectionString);
		await context.GetService<IMigrator>().MigrateAsync(context.Database.GetMigrations().Single(name => name.EndsWith("_AddSpotAvailabilityCounts", StringComparison.Ordinal))).ConfigureAwait(false);
		return context;
	}

	/// <summary>
	/// Publishes the documents as the City documents of Brussels, last checked at <see cref="LastCheck"/> and failing since.
	/// </summary>
	/// <param name="context">The context on the database.</param>
	/// <param name="documents">The documents, in order.</param>
	/// <returns>A task that completes when the rows are written.</returns>
	private static async Task PublishAsync(ParkingDataDbContext context, List<SourceFingerprint> documents)
	{
		var area = Guid.NewGuid();
		var snapshot = Guid.NewGuid();
		var hash = HashOf(documents);
		await context.Database.ExecuteSqlAsync($"INSERT INTO coverage_areas (\"Id\", \"Code\", \"Kind\", \"Schedules\", \"IsDeleted\", \"Version\") VALUES ({area}, 'bruxelles', 'Municipality', '[]'::jsonb, false, 1)").ConfigureAwait(false);
		await context.Database.ExecuteSqlAsync($"INSERT INTO dataset_snapshots (\"Id\", \"AreaCode\", \"Source\", \"FetchedAtUtc\", \"ContentHash\", \"RowCount\", \"Status\", \"Version\") VALUES ({snapshot}, 'bruxelles', 'CityDocuments', {LastCheck}, {hash}, {documents.Count}, 'Published', 2)").ConfigureAwait(false);
		await context.Database.ExecuteSqlAsync($"INSERT INTO published_datasets (\"Id\", \"Source\", \"SnapshotId\", \"RowCount\", \"ContentHash\", \"VerifiedAtUtc\", \"LastFailureCode\", \"LastFailedAtUtc\", \"CoverageAreaId\") VALUES ({Guid.NewGuid()}, 'CityDocuments', {snapshot}, {documents.Count}, {hash}, {LastCheck}, 'City.Timeout', {LastCheck.AddDays(1)}, {area})").ConfigureAwait(false);
		foreach (var (ordinal, document) in documents.Index())
		{
			await context.Database.ExecuteSqlAsync($"INSERT INTO official_documents (\"SnapshotId\", \"Ordinal\", \"Url\", \"ETag\", \"Length\", \"LastModified\", \"Sha256\") VALUES ({snapshot}, {ordinal}, {document.Url}, {document.ETag}, {document.Length}, {document.LastModified}, {document.Sha256})").ConfigureAwait(false);
		}
	}

	/// <summary>
	/// Reads the street lists of the City sectors seed, in the order of the check.
	/// </summary>
	/// <returns>The ten fingerprints.</returns>
	private static List<SourceFingerprint> ReadStreetLists() => InOrderOfTheCheck(ReferenceSeedReader.ReadCitySectors());

	/// <summary>
	/// Reads every document the sectors of both seeds need, in the order of the check.
	/// </summary>
	/// <returns>The eleven fingerprints.</returns>
	private static List<SourceFingerprint> ReadAllDocuments() => InOrderOfTheCheck(ReferenceSeedReader.ReadCitySectors().Concat(ReferenceSeedReader.ReadToleranceSectors()));

	/// <summary>
	/// Lists the distinct documents of the sectors, ordered the way the check reads them.
	/// </summary>
	/// <param name="sectors">The sectors.</param>
	/// <returns>The fingerprints.</returns>
	private static List<SourceFingerprint> InOrderOfTheCheck(IEnumerable<SectorDefinition> sectors)
	{
		return [.. sectors.SelectMany(sector => sector.Sources).Distinct().OrderBy(document => document.Url, StringComparer.Ordinal)];
	}

	/// <summary>
	/// Computes the content hash a publication of the documents stores.
	/// </summary>
	/// <param name="documents">The documents, in order.</param>
	/// <returns>The hash, lower-case hexadecimal.</returns>
	private static string HashOf(List<SourceFingerprint> documents)
	{
		using var hasher = new CanonicalRowHasher(DocumentsTable);
		foreach (var document in documents)
		{
			hasher.AppendRow([document.Url, document.ETag, document.Length, document.LastModified, document.Sha256]);
		}

		return hasher.Finish(documents.Count).Value;
	}
	#endregion
}
