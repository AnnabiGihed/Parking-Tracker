using Microsoft.EntityFrameworkCore;
using Npgsql;
using ParkingTracker.Domain.Features.CoverageAreas.Aggregates;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.CoverageAreas;
using ParkingTracker.Testing.PostgreSql;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Tests.Features.Shared.Database;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Tests for <c>deploy/sql/restore-checks.sql</c> (architecture-v2 7.5, ADR-0028) on a migrated PostGIS database. The
///              tests run the same text that <c>pt-backup restore-test</c> pipes into <c>psql</c>: the checks, then the erasure SQL
///              on an empty import table inside a transaction that is rolled back. A migrated empty database and a fresh published
///              dataset pass; a verification more than 48 hours older than the dump, or a published dataset on a snapshot that is
///              not published, fails the script; and the erasure log is the same afterwards.
/// </summary>
[Collection(PostgisServerGroup.Name)]
public sealed class RestoreChecksTests
{
	#region Fields
	/// <summary>
	/// The shared server.
	/// </summary>
	private readonly PostgisServer server;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="RestoreChecksTests"/> class.
	/// </summary>
	/// <param name="server">The shared server.</param>
	public RestoreChecksTests(PostgisServer server)
	{
		this.server = server;
	}
	#endregion

	#region Restore Check Tests
	/// <summary>
	/// Verifies that a migrated database without data passes.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task RestoreChecks_OnAMigratedEmptyDatabase_ShouldPass()
	{
		var database = await MigrateAsync();

		var (exitCode, stderr) = await RunChecksAsync(database, ParkingDataTestSupport.Start.AddHours(1));

		exitCode.Should().Be(0, stderr);
	}

	/// <summary>
	/// Verifies that a dataset verified shortly before the dump passes.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task RestoreChecks_WithAFreshPublishedDataset_ShouldPass()
	{
		var database = await MigrateAsync();
		await PublishAsync(database, markSnapshotPublished: true);

		var (exitCode, stderr) = await RunChecksAsync(database, ParkingDataTestSupport.Start.AddHours(1));

		exitCode.Should().Be(0, stderr);
	}

	/// <summary>
	/// Verifies that a newest verification more than 48 hours older than the dump fails the script.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task RestoreChecks_WithANewestVerificationOlderThan48Hours_ShouldFail()
	{
		var database = await MigrateAsync();
		await PublishAsync(database, markSnapshotPublished: true);

		var (exitCode, stderr) = await RunChecksAsync(database, ParkingDataTestSupport.Start.AddDays(3));

		exitCode.Should().NotBe(0);
		stderr.Should().Contain("48 h");
	}

	/// <summary>
	/// Verifies that a published dataset on a snapshot that is only staged fails the script.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task RestoreChecks_WithAPublishedDatasetOnAStagedSnapshot_ShouldFail()
	{
		var database = await MigrateAsync();
		await PublishAsync(database, markSnapshotPublished: false);

		var (exitCode, _) = await RunChecksAsync(database, ParkingDataTestSupport.Start.AddHours(1));

		exitCode.Should().NotBe(0);
	}

	/// <summary>
	/// Verifies that the erasure SQL inside the script is rolled back, so the erasure log is the same afterwards.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task RestoreChecks_ShouldLeaveTheErasureLogUnchanged()
	{
		var database = await MigrateAsync();
		await RunAdminAsync(database, "INSERT INTO erasure_log (\"SubjectHash\", \"ErasedOn\") VALUES ('a', current_date), ('b', current_date - 400)");
		var before = await CountErasuresAsync(database);

		var (exitCode, stderr) = await RunChecksAsync(database, ParkingDataTestSupport.Start.AddHours(1));

		exitCode.Should().Be(0, stderr);
		(await CountErasuresAsync(database)).Should().Be(before).And.Be(2);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Makes a migrated database on the server.
	/// </summary>
	/// <returns>The database.</returns>
	private async Task<TestDatabase> MigrateAsync()
	{
		var database = await server.CreateEmptyDatabaseAsync().ConfigureAwait(false);
		using var context = ParkingDataTestSupport.CreateContext(database.AdminConnectionString);
		await context.Database.MigrateAsync().ConfigureAwait(false);
		return database;
	}

	/// <summary>
	/// Saves the City of Brussels with a published dataset, on a snapshot that is published or only staged.
	/// </summary>
	/// <param name="database">The database.</param>
	/// <param name="markSnapshotPublished">Whether the snapshot of the dataset is set to published.</param>
	/// <returns>A task that completes when the data is saved.</returns>
	private static async Task PublishAsync(TestDatabase database, bool markSnapshotPublished)
	{
		var snapshot = await ParkingDataTestSupport.SaveStagedSnapshotAsync(database.AdminConnectionString, SourceKind.Zones, 1).ConfigureAwait(false);
		var area = CoverageArea.Create(AreaCode.Create(CoverageArea.CityOfBrusselsCode).Value, AreaKind.Municipality).Value;
		area.PublishDataset(SourceKind.Zones, snapshot.Id, 100, snapshot.ContentHash, PublicationGuard.Default, ParkingDataTestSupport.Start).IsSuccess.Should().BeTrue();
		using (var context = ParkingDataTestSupport.CreateContext(database.AdminConnectionString))
		{
			await new CoverageAreaRepository(context).AddAsync(area).ConfigureAwait(false);
			await context.SaveChangesAsync().ConfigureAwait(false);
		}

		if (markSnapshotPublished)
		{
			await RunAdminAsync(database, "UPDATE dataset_snapshots SET \"Status\" = 'Published'").ConfigureAwait(false);
		}
	}

	/// <summary>
	/// Runs the script that <c>pt-backup</c> pipes into <c>psql</c> after a restore: the checks, then the erasure SQL on an empty import table, rolled back.
	/// </summary>
	/// <param name="database">The database.</param>
	/// <param name="dumpedAt">The moment of the dump.</param>
	/// <returns>The exit code and the standard error of <c>psql</c>.</returns>
	private async Task<(long? ExitCode, string Stderr)> RunChecksAsync(TestDatabase database, DateTimeOffset dumpedAt)
	{
		var checks = await File.ReadAllTextAsync("restore-checks.sql").ConfigureAwait(false);
		var erasure = await File.ReadAllTextAsync("erasure-reapply.sql").ConfigureAwait(false);
		var script = checks + "\nBEGIN;\nCREATE TEMP TABLE erasure_import (subject_hash text, erased_on date);\n" + erasure + "\nROLLBACK;\n";
		var variables = new Dictionary<string, string>(StringComparer.Ordinal) { ["dumped_at"] = dumpedAt.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", System.Globalization.CultureInfo.InvariantCulture) };
		return await server.RunPsqlAsync(database, script, variables).ConfigureAwait(false);
	}

	/// <summary>
	/// Runs one statement as the superuser.
	/// </summary>
	/// <param name="database">The database.</param>
	/// <param name="statement">The statement.</param>
	/// <returns>A task that completes when the statement has run.</returns>
	private static async Task RunAdminAsync(TestDatabase database, string statement)
	{
		using var connection = new NpgsqlConnection(database.AdminConnectionString);
		await connection.OpenAsync().ConfigureAwait(false);
		using var command = new NpgsqlCommand(statement, connection);
		_ = await command.ExecuteNonQueryAsync().ConfigureAwait(false);
	}

	/// <summary>
	/// Counts the rows of the erasure log.
	/// </summary>
	/// <param name="database">The database.</param>
	/// <returns>The number of rows.</returns>
	private static async Task<long> CountErasuresAsync(TestDatabase database)
	{
		using var connection = new NpgsqlConnection(database.AdminConnectionString);
		await connection.OpenAsync().ConfigureAwait(false);
		using var command = new NpgsqlCommand("SELECT count(*) FROM erasure_log", connection);
		return (long)(await command.ExecuteScalarAsync().ConfigureAwait(false))!;
	}
	#endregion
}
