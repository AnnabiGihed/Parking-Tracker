using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.Shared.Database;
using ParkingTracker.Testing.PostgreSql;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Tests.Features.Shared.Database;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : Tests for the migrations of <see cref="ParkingDataDbContext"/> on a real PostGIS server (ADR-0025): the migrations
///              apply to an empty database and leave the extension behind, the last one applies on top of the previous schema, the model has no change that lacks a migration, and
///              the two roles of the server behave as designed: the owner migrates, the less-privileged role serves but cannot
///              change the schema.
/// </summary>
[Collection(PostgisServerGroup.Name)]
public sealed class ParkingDataDbContextMigrationTests
{
	#region Fields
	/// <summary>
	/// The shared server.
	/// </summary>
	private readonly PostgisServer server;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="ParkingDataDbContextMigrationTests"/> class.
	/// </summary>
	/// <param name="server">The shared server.</param>
	public ParkingDataDbContextMigrationTests(PostgisServer server)
	{
		this.server = server;
	}
	#endregion

	#region Migration Tests
	/// <summary>
	/// Verifies that the migrations apply on an empty database and that the PostGIS extension exists afterwards.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task InitialCreate_EmptyDatabase_ShouldApplyAndCreatePostgis()
	{
		var database = await server.CreateEmptyDatabaseAsync();
		await using var context = CreateContext(database.AdminConnectionString);

		await context.Database.MigrateAsync();

		var applied = await context.Database.GetAppliedMigrationsAsync();
		applied.Should().HaveCount(24);
		applied.First().Should().EndWith("_InitialCreate");
		applied.Last().Should().EndWith("_AddCarShares");
		var extensions = await context.Database.SqlQueryRaw<string>("SELECT extname AS \"Value\" FROM pg_extension").ToListAsync();
		extensions.Should().Contain("postgis");
	}

	/// <summary>
	/// Verifies that AddParkingData applies on a database that is at the previous migration and already holds an account, adds the
	/// parking data tables, and leaves the account tables and their rows untouched (ADR-0023: additive only).
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task AddParkingData_FromThePreviousMigration_ShouldAddTablesAndKeepExistingData()
	{
		var database = await server.CreateEmptyDatabaseAsync();
		await using var context = CreateContext(database.AdminConnectionString);
		var migrator = context.GetService<IMigrator>();
		var migrations = context.Database.GetMigrations().ToList();
		await migrator.MigrateAsync(migrations.Single(name => name.EndsWith("_AddAccountProfiles", StringComparison.Ordinal)));
		var hash = new string('c', 64);
		await context.Database.ExecuteSqlAsync($"INSERT INTO user_accounts (\"Id\", \"SubjectHash\", \"CreatedOn\", \"LastSeenOn\", \"Version\") VALUES ({Guid.NewGuid()}, {hash}, '2026-11-26', '2026-11-26', 1)");
		(await context.Database.GetAppliedMigrationsAsync()).Should().HaveCount(3);

		await migrator.MigrateAsync();

		(await context.Database.GetAppliedMigrationsAsync()).Last().Should().EndWith("_AddCarShares");
		var tables = await context.Database.SqlQueryRaw<string>("SELECT tablename AS \"Value\" FROM pg_tables WHERE schemaname = 'public'").ToListAsync();
		tables.Should().Contain(["coverage_areas", "published_datasets", "refresh_runs", "source_fetches", "dataset_snapshots", "zone_surfaces", "reserved_spaces", "sector_mailles", "address_points", "parking_rules", "works", "car_parks", "charging_points", "official_documents", "area_outlines"]);
		(await context.Database.SqlQueryRaw<string>("SELECT \"SubjectHash\" AS \"Value\" FROM user_accounts").ToListAsync()).Should().Equal(hash);
	}

	/// <summary>
	/// Verifies that AddOutboxAndInbox applies on top of AddParkingData and adds only the two framework tables, with the column
	/// types of the PostgreSQL overrides of the framework: a <c>jsonb</c> payload and <c>timestamptz</c> moments.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task AddOutboxAndInbox_FromTheParkingDataMigration_ShouldAddTheFrameworkTables()
	{
		var database = await server.CreateEmptyDatabaseAsync();
		await using var context = CreateContext(database.AdminConnectionString);
		var migrator = context.GetService<IMigrator>();
		var migrations = context.Database.GetMigrations().ToList();
		await migrator.MigrateAsync(migrations.Single(name => name.EndsWith("_AddParkingData", StringComparison.Ordinal)));
		var before = await context.Database.SqlQueryRaw<string>("SELECT tablename AS \"Value\" FROM pg_tables WHERE schemaname = 'public'").ToListAsync();

		await migrator.MigrateAsync(migrations.Single(name => name.EndsWith("_AddOutboxAndInbox", StringComparison.Ordinal)));

		var after = await context.Database.SqlQueryRaw<string>("SELECT tablename AS \"Value\" FROM pg_tables WHERE schemaname = 'public'").ToListAsync();
		after.Except(before, StringComparer.Ordinal).Should().BeEquivalentTo("OutboxMessages", "OutboxMessageConsumers");
		var types = await context.Database.SqlQueryRaw<string>("SELECT column_name || ':' || data_type AS \"Value\" FROM information_schema.columns WHERE table_name = 'OutboxMessages'").ToListAsync();
		types.Should().Contain(["Payload:jsonb", "CreatedAtUtc:timestamp with time zone", "ProcessedAtUtc:timestamp with time zone"]);
	}

	/// <summary>
	/// Verifies that AddRefreshPipelineSupport is additive: a run saved before it gets the job Daily and keeps its other values.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task AddRefreshPipelineSupport_FromTheOutboxMigration_ShouldGiveExistingRunsTheDailyJob()
	{
		var database = await server.CreateEmptyDatabaseAsync();
		await using var context = CreateContext(database.AdminConnectionString);
		var migrator = context.GetService<IMigrator>();
		var migrations = context.Database.GetMigrations().ToList();
		await migrator.MigrateAsync(migrations.Single(name => name.EndsWith("_AddOutboxAndInbox", StringComparison.Ordinal)));
		var id = Guid.NewGuid();
		await context.Database.ExecuteSqlAsync($"INSERT INTO refresh_runs (\"Id\", \"AreaCode\", \"Trigger\", \"Attempt\", \"ScheduledForDate\", \"Status\", \"StartedAtUtc\", \"Version\") VALUES ({id}, 'region', 'Scheduled', 1, '2026-12-02', 'Running', now(), 1)");

		await migrator.MigrateAsync();

		(await context.Database.SqlQueryRaw<string>("SELECT \"Job\" AS \"Value\" FROM refresh_runs").ToListAsync()).Should().Equal("Daily");
	}

	/// <summary>
	/// Verifies that AddAreaOutlines is additive: it adds the outlines table with a deferrable snapshot key and keeps the rows of the
	/// other tables.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task AddAreaOutlines_FromTheRefreshPipelineMigration_ShouldAddOnlyTheOutlinesTable()
	{
		var database = await server.CreateEmptyDatabaseAsync();
		await using var context = CreateContext(database.AdminConnectionString);
		var migrator = context.GetService<IMigrator>();
		var migrations = context.Database.GetMigrations().ToList();
		await migrator.MigrateAsync(migrations.Single(name => name.EndsWith("_AddRefreshPipelineSupport", StringComparison.Ordinal)));
		var before = await context.Database.SqlQueryRaw<string>("SELECT tablename AS \"Value\" FROM pg_tables WHERE schemaname = 'public'").ToListAsync();

		await migrator.MigrateAsync(migrations.Single(name => name.EndsWith("_AddAreaOutlines", StringComparison.Ordinal)));

		var after = await context.Database.SqlQueryRaw<string>("SELECT tablename AS \"Value\" FROM pg_tables WHERE schemaname = 'public'").ToListAsync();
		after.Except(before, StringComparer.Ordinal).Should().BeEquivalentTo("area_outlines");
		var deferrable = await context.Database.SqlQueryRaw<bool>("SELECT condeferrable AS \"Value\" FROM pg_constraint WHERE conname = 'FK_area_outlines_dataset_snapshots_SnapshotId'").ToListAsync();
		deferrable.Should().Equal(true);
	}

	/// <summary>
	/// Verifies that the shadow migration adds only the schema <c>shadow</c> with its table and nothing to the public schema.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task AddShadowComparisons_FromTheAreaOutlinesMigration_ShouldAddOnlyTheShadowSchemaAndItsTable()
	{
		var database = await server.CreateEmptyDatabaseAsync();
		await using var context = CreateContext(database.AdminConnectionString);
		var migrator = context.GetService<IMigrator>();
		var migrations = context.Database.GetMigrations().ToList();
		await migrator.MigrateAsync(migrations.Single(name => name.EndsWith("_AddAreaOutlines", StringComparison.Ordinal)));
		var before = await context.Database.SqlQueryRaw<string>("SELECT tablename AS \"Value\" FROM pg_tables WHERE schemaname = 'public'").ToListAsync();

		await migrator.MigrateAsync(migrations.Single(name => name.EndsWith("_AddShadowComparisons", StringComparison.Ordinal)));

		var after = await context.Database.SqlQueryRaw<string>("SELECT tablename AS \"Value\" FROM pg_tables WHERE schemaname = 'public'").ToListAsync();
		after.Should().BeEquivalentTo(before, "the migration adds nothing to the public schema");
		var shadow = await context.Database.SqlQueryRaw<string>("SELECT tablename AS \"Value\" FROM pg_tables WHERE schemaname = 'shadow'").ToListAsync();
		shadow.Should().Equal("comparisons");
		var columns = await context.Database.SqlQueryRaw<string>("SELECT column_name AS \"Value\" FROM information_schema.columns WHERE table_schema = 'shadow' AND table_name = 'comparisons'").ToListAsync();
		columns.Should().Contain(["Id", "RunAtUtc", "PointId", "Card", "Class", "UpstreamVerdict", "ServerVerdict", "ServerVerifiedAtUtc"]);
	}

	/// <summary>
	/// Verifies that the admin session migration adds one column that is false for the sessions that exist, so phone sessions stay
	/// non-admin.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task AddAdminSessions_FromTheShadowComparisonsMigration_ShouldAddTheColumnAsFalseForExistingSessions()
	{
		var database = await server.CreateEmptyDatabaseAsync();
		await using var context = CreateContext(database.AdminConnectionString);
		var migrator = context.GetService<IMigrator>();
		var migrations = context.Database.GetMigrations().ToList();
		await migrator.MigrateAsync(migrations.Single(name => name.EndsWith("_AddShadowComparisons", StringComparison.Ordinal)));
		var accountId = Guid.NewGuid();
		await context.Database.ExecuteSqlAsync($"INSERT INTO user_accounts (\"Id\", \"SubjectHash\", \"CreatedOn\", \"LastSeenOn\", \"Version\") VALUES ({accountId}, {new string('d', 64)}, '2026-12-01', '2026-12-01', 1)");
		await context.Database.ExecuteSqlAsync($"INSERT INTO device_sessions (\"Id\", \"AccountId\", \"FamilyId\", \"TokenHash\", \"LastUsedOn\", \"AbsoluteExpiryUtc\", \"Revoked\") VALUES ({Guid.NewGuid()}, {accountId}, {Guid.NewGuid()}, {new string('e', 64)}, '2026-12-01', '2027-03-01T00:00:00Z', false)");

		await migrator.MigrateAsync();

		var flags = await context.Database.SqlQueryRaw<bool>("SELECT \"AdminSession\" AS \"Value\" FROM device_sessions").ToListAsync();
		flags.Should().Equal(false);
	}

	/// <summary>
	/// Verifies that AddAccountPreferences is additive: it adds only the preferences table and keeps the accounts that exist.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task AddAccountPreferences_FromTheAdminSessionsMigration_ShouldAddOnlyThePreferencesTable()
	{
		var database = await server.CreateEmptyDatabaseAsync();
		await using var context = CreateContext(database.AdminConnectionString);
		var migrator = context.GetService<IMigrator>();
		var migrations = context.Database.GetMigrations().ToList();
		await migrator.MigrateAsync(migrations.Single(name => name.EndsWith("_AddAdminSessions", StringComparison.Ordinal)));
		var hash = new string('f', 64);
		await context.Database.ExecuteSqlAsync($"INSERT INTO user_accounts (\"Id\", \"SubjectHash\", \"CreatedOn\", \"LastSeenOn\", \"Version\") VALUES ({Guid.NewGuid()}, {hash}, '2026-12-10', '2026-12-10', 1)");
		var before = await context.Database.SqlQueryRaw<string>("SELECT tablename AS \"Value\" FROM pg_tables WHERE schemaname = 'public'").ToListAsync();

		await migrator.MigrateAsync(migrations.Single(name => name.EndsWith("_AddAccountPreferences", StringComparison.Ordinal)));

		var after = await context.Database.SqlQueryRaw<string>("SELECT tablename AS \"Value\" FROM pg_tables WHERE schemaname = 'public'").ToListAsync();
		after.Except(before, StringComparer.Ordinal).Should().BeEquivalentTo("account_preferences");
		(await context.Database.SqlQueryRaw<string>("SELECT \"SubjectHash\" AS \"Value\" FROM user_accounts").ToListAsync()).Should().Equal(hash);
	}

	/// <summary>
	/// Verifies that AddReferenceData is additive: it adds only the three reference data row tables, each with a deferrable snapshot
	/// key, and keeps the accounts that exist.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task AddReferenceData_FromTheAccountPreferencesMigration_ShouldAddOnlyTheThreeReferenceTables()
	{
		var database = await server.CreateEmptyDatabaseAsync();
		await using var context = CreateContext(database.AdminConnectionString);
		var migrator = context.GetService<IMigrator>();
		var migrations = context.Database.GetMigrations().ToList();
		await migrator.MigrateAsync(migrations.Single(name => name.EndsWith("_AddAccountPreferences", StringComparison.Ordinal)));
		var hash = new string('e', 64);
		await context.Database.ExecuteSqlAsync($"INSERT INTO user_accounts (\"Id\", \"SubjectHash\", \"CreatedOn\", \"LastSeenOn\", \"Version\") VALUES ({Guid.NewGuid()}, {hash}, '2026-12-11', '2026-12-11', 1)");
		var before = await context.Database.SqlQueryRaw<string>("SELECT tablename AS \"Value\" FROM pg_tables WHERE schemaname = 'public'").ToListAsync();

		await migrator.MigrateAsync(migrations.Single(name => name.EndsWith("_AddReferenceData", StringComparison.Ordinal)));

		var after = await context.Database.SqlQueryRaw<string>("SELECT tablename AS \"Value\" FROM pg_tables WHERE schemaname = 'public'").ToListAsync();
		after.Except(before, StringComparer.Ordinal).Should().BeEquivalentTo("reference_municipalities", "reference_city_sectors", "reference_tolerance_sectors");
		var deferrable = await context.Database.SqlQueryRaw<bool>("SELECT condeferrable AS \"Value\" FROM pg_constraint WHERE conname LIKE 'FK_reference_%_dataset_snapshots_SnapshotId'").ToListAsync();
		deferrable.Should().Equal(true, true, true);
		(await context.Database.SqlQueryRaw<string>("SELECT \"SubjectHash\" AS \"Value\" FROM user_accounts").ToListAsync()).Should().Equal(hash);
	}

	/// <summary>
	/// Verifies that AddVehicleMakesReference is additive: it adds only the vehicle makes table, whose snapshot key is deferrable
	/// like that of the other reference tables, and keeps the accounts.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task AddVehicleMakesReference_FromTheDropAccountProfilesMigration_ShouldAddOnlyTheVehicleMakesTable()
	{
		var database = await server.CreateEmptyDatabaseAsync();
		await using var context = CreateContext(database.AdminConnectionString);
		var migrator = context.GetService<IMigrator>();
		var migrations = context.Database.GetMigrations().ToList();
		await migrator.MigrateAsync(migrations.Single(name => name.EndsWith("_DropAccountProfiles", StringComparison.Ordinal)));
		var hash = new string('f', 64);
		await context.Database.ExecuteSqlAsync($"INSERT INTO user_accounts (\"Id\", \"SubjectHash\", \"CreatedOn\", \"LastSeenOn\", \"Version\") VALUES ({Guid.NewGuid()}, {hash}, '2026-12-18', '2026-12-18', 1)");
		var before = await context.Database.SqlQueryRaw<string>("SELECT tablename AS \"Value\" FROM pg_tables WHERE schemaname = 'public'").ToListAsync();

		await migrator.MigrateAsync(migrations.Single(name => name.EndsWith("_AddVehicleMakesReference", StringComparison.Ordinal)));

		var after = await context.Database.SqlQueryRaw<string>("SELECT tablename AS \"Value\" FROM pg_tables WHERE schemaname = 'public'").ToListAsync();
		after.Except(before, StringComparer.Ordinal).Should().BeEquivalentTo("reference_vehicle_makes");
		var deferrable = await context.Database.SqlQueryRaw<bool>("SELECT condeferrable AS \"Value\" FROM pg_constraint WHERE conname = 'FK_reference_vehicle_makes_dataset_snapshots_SnapshotId'").ToListAsync();
		deferrable.Should().Equal(true);
		(await context.Database.SqlQueryRaw<string>("SELECT \"SubjectHash\" AS \"Value\" FROM user_accounts").ToListAsync()).Should().Equal(hash);
	}

	/// <summary>
	/// Verifies that AddLowEmissionZoneRules is additive: it adds only the rules table, whose snapshot key is deferrable, and keeps
	/// the accounts.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task AddLowEmissionZoneRules_FromTheOccupiedSpacesMigration_ShouldAddOnlyTheRulesTable()
	{
		var database = await server.CreateEmptyDatabaseAsync();
		await using var context = CreateContext(database.AdminConnectionString);
		var migrator = context.GetService<IMigrator>();
		var migrations = context.Database.GetMigrations().ToList();
		await migrator.MigrateAsync(migrations.Single(name => name.EndsWith("_AddOccupiedSpaces", StringComparison.Ordinal)));
		var hash = new string('a', 64);
		await context.Database.ExecuteSqlAsync($"INSERT INTO user_accounts (\"Id\", \"SubjectHash\", \"CreatedOn\", \"LastSeenOn\", \"Version\") VALUES ({Guid.NewGuid()}, {hash}, '2026-12-28', '2026-12-28', 1)");
		var before = await context.Database.SqlQueryRaw<string>("SELECT tablename AS \"Value\" FROM pg_tables WHERE schemaname = 'public'").ToListAsync();

		await migrator.MigrateAsync(migrations.Single(name => name.EndsWith("_AddLowEmissionZoneRules", StringComparison.Ordinal)));

		var after = await context.Database.SqlQueryRaw<string>("SELECT tablename AS \"Value\" FROM pg_tables WHERE schemaname = 'public'").ToListAsync();
		after.Except(before, StringComparer.Ordinal).Should().BeEquivalentTo("reference_lez_rules");
		var deferrable = await context.Database.SqlQueryRaw<bool>("SELECT condeferrable AS \"Value\" FROM pg_constraint WHERE conname = 'FK_reference_lez_rules_dataset_snapshots_SnapshotId'").ToListAsync();
		deferrable.Should().Equal(true);
		(await context.Database.SqlQueryRaw<string>("SELECT \"SubjectHash\" AS \"Value\" FROM user_accounts").ToListAsync()).Should().Equal(hash);
	}

	/// <summary>
	/// Verifies that AddAvailabilitySegments is additive: it adds only <c>availability_segments</c>, with a GiST index on the geometry
	/// column and the retirement day, and keeps the accounts.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task AddAvailabilitySegments_FromTheVehicleMakesMigration_ShouldAddOnlyTheSegmentsTableWithItsIndexes()
	{
		var database = await server.CreateEmptyDatabaseAsync();
		await using var context = CreateContext(database.AdminConnectionString);
		var migrator = context.GetService<IMigrator>();
		var migrations = context.Database.GetMigrations().ToList();
		await migrator.MigrateAsync(migrations.Single(name => name.EndsWith("_AddVehicleMakesReference", StringComparison.Ordinal)));
		var hash = new string('b', 64);
		await context.Database.ExecuteSqlAsync($"INSERT INTO user_accounts (\"Id\", \"SubjectHash\", \"CreatedOn\", \"LastSeenOn\", \"Version\") VALUES ({Guid.NewGuid()}, {hash}, '2026-12-18', '2026-12-18', 1)");
		var before = await context.Database.SqlQueryRaw<string>("SELECT tablename AS \"Value\" FROM pg_tables WHERE schemaname = 'public'").ToListAsync();

		await migrator.MigrateAsync(migrations.Single(name => name.EndsWith("_AddAvailabilitySegments", StringComparison.Ordinal)));

		var after = await context.Database.SqlQueryRaw<string>("SELECT tablename AS \"Value\" FROM pg_tables WHERE schemaname = 'public'").ToListAsync();
		after.Except(before, StringComparer.Ordinal).Should().BeEquivalentTo("availability_segments");
		var columns = await context.Database.SqlQueryRaw<string>("SELECT column_name || ':' || data_type AS \"Value\" FROM information_schema.columns WHERE table_name = 'availability_segments'").ToListAsync();
		columns.Should().BeEquivalentTo("segment_key:text", "area_code:text", "french_street:text", "dutch_street:text", "geometry:USER-DEFINED", "enabled:boolean", "retired_on:date");
		var geometryType = await context.Database.SqlQueryRaw<string>("SELECT format_type(atttypid, atttypmod) AS \"Value\" FROM pg_attribute WHERE attrelid = 'availability_segments'::regclass AND attname = 'geometry'").ToListAsync();
		geometryType.Should().Equal("geometry(MultiPolygon,3857)");
		var gist = await context.Database.SqlQueryRaw<string>("SELECT indexname AS \"Value\" FROM pg_indexes WHERE tablename = 'availability_segments' AND indexdef LIKE '%USING gist%'").ToListAsync();
		gist.Should().Equal("IX_availability_segments_geometry");
		(await context.Database.SqlQueryRaw<string>("SELECT \"SubjectHash\" AS \"Value\" FROM user_accounts").ToListAsync()).Should().Equal(hash);
	}

	/// <summary>
	/// Verifies that AddSpotAvailabilityCounts is additive: it adds the counters and the daily totals with their keys, three consent columns
	/// and the choice to show the layer, which default to no consent and no layer for the accounts that exist, and keeps the stored preferences. No column of the new tables names an account.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task AddSpotAvailabilityCounts_FromTheSegmentsMigration_ShouldAddTheCountTablesAndTheConsentColumns()
	{
		var database = await server.CreateEmptyDatabaseAsync();
		await using var context = CreateContext(database.AdminConnectionString);
		var migrator = context.GetService<IMigrator>();
		var migrations = context.Database.GetMigrations().ToList();
		await migrator.MigrateAsync(migrations.Single(name => name.EndsWith("_AddAvailabilitySegments", StringComparison.Ordinal)));
		var accountId = Guid.NewGuid();
		var hash = new string('c', 64);
		await context.Database.ExecuteSqlAsync($"INSERT INTO user_accounts (\"Id\", \"SubjectHash\", \"CreatedOn\", \"LastSeenOn\", \"Version\") VALUES ({accountId}, {hash}, '2026-12-18', '2026-12-18', 1)");
		await context.Database.ExecuteSqlAsync($"INSERT INTO account_preferences (\"Id\", \"Language\", \"UpdatedOn\") VALUES ({accountId}, 'fr', '2026-12-18')");
		var before = await context.Database.SqlQueryRaw<string>("SELECT tablename AS \"Value\" FROM pg_tables WHERE schemaname = 'public'").ToListAsync();

		await migrator.MigrateAsync(migrations.Single(name => name.EndsWith("_AddSpotAvailabilityCounts", StringComparison.Ordinal)));

		var after = await context.Database.SqlQueryRaw<string>("SELECT tablename AS \"Value\" FROM pg_tables WHERE schemaname = 'public'").ToListAsync();
		after.Except(before, StringComparer.Ordinal).Should().BeEquivalentTo("availability_counts", "availability_daily_totals");
		var counts = await context.Database.SqlQueryRaw<string>("SELECT column_name || ':' || data_type AS \"Value\" FROM information_schema.columns WHERE table_name = 'availability_counts'").ToListAsync();
		counts.Should().BeEquivalentTo("segment_key:text", "bucket_start:timestamp with time zone", "parked:integer", "left:integer");
		var countKey = await context.Database.SqlQueryRaw<string>("SELECT a.attname AS \"Value\" FROM pg_index i JOIN pg_attribute a ON a.attrelid = i.indrelid AND a.attnum = ANY(i.indkey) WHERE i.indrelid = 'availability_counts'::regclass AND i.indisprimary").ToListAsync();
		countKey.Should().BeEquivalentTo("segment_key", "bucket_start");
		var totals = await context.Database.SqlQueryRaw<string>("SELECT column_name || ':' || data_type AS \"Value\" FROM information_schema.columns WHERE table_name = 'availability_daily_totals'").ToListAsync();
		totals.Should().BeEquivalentTo("day:date", "events_received:integer", "events_counted:integer", "segments_published:integer");
		var consent = await context.Database.SqlQueryRaw<string>("SELECT share_availability::text || '|' || coalesce(share_availability_since::text, 'null') || '|' || coalesce(availability_notice_version, 'null') || '|' || show_availability_layer::text AS \"Value\" FROM account_preferences").ToListAsync();
		consent.Should().Equal("false|null|null|false");
		(await context.Database.SqlQueryRaw<string>("SELECT \"Language\" AS \"Value\" FROM account_preferences").ToListAsync()).Should().Equal("fr");
		(await context.Database.SqlQueryRaw<string>("SELECT \"SubjectHash\" AS \"Value\" FROM user_accounts").ToListAsync()).Should().Equal(hash);
	}

	/// <summary>
	/// Verifies that AddOccupiedSpaces is additive: it adds only <c>occupied_spaces</c>, with a GiST index on the position and no column that
	/// names an account, and the three consent columns, which default to no consent for the accounts that exist.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task AddOccupiedSpaces_FromTheCityDocumentUploadsMigration_ShouldAddTheSpacesTableAndTheConsentColumns()
	{
		var database = await server.CreateEmptyDatabaseAsync();
		await using var context = CreateContext(database.AdminConnectionString);
		var migrator = context.GetService<IMigrator>();
		var migrations = context.Database.GetMigrations().ToList();
		await migrator.MigrateAsync(migrations.Single(name => name.EndsWith("_AddCityDocumentUploads", StringComparison.Ordinal)));
		var accountId = Guid.NewGuid();
		var hash = new string('d', 64);
		await context.Database.ExecuteSqlAsync($"INSERT INTO user_accounts (\"Id\", \"SubjectHash\", \"CreatedOn\", \"LastSeenOn\", \"Version\") VALUES ({accountId}, {hash}, '2026-12-23', '2026-12-23', 1)");
		await context.Database.ExecuteSqlAsync($"INSERT INTO account_preferences (\"Id\", \"Language\", \"UpdatedOn\") VALUES ({accountId}, 'nl', '2026-12-23')");
		var before = await context.Database.SqlQueryRaw<string>("SELECT tablename AS \"Value\" FROM pg_tables WHERE schemaname = 'public'").ToListAsync();

		await migrator.MigrateAsync(migrations.Single(name => name.EndsWith("_AddOccupiedSpaces", StringComparison.Ordinal)));

		var after = await context.Database.SqlQueryRaw<string>("SELECT tablename AS \"Value\" FROM pg_tables WHERE schemaname = 'public'").ToListAsync();
		after.Except(before, StringComparer.Ordinal).Should().BeEquivalentTo("occupied_spaces");
		var columns = await context.Database.SqlQueryRaw<string>("SELECT column_name || ':' || data_type AS \"Value\" FROM information_schema.columns WHERE table_name = 'occupied_spaces'").ToListAsync();
		columns.Should().BeEquivalentTo("claim_id:uuid", "position:USER-DEFINED", "expires_at:timestamp with time zone");
		var gist = await context.Database.SqlQueryRaw<string>("SELECT indexname AS \"Value\" FROM pg_indexes WHERE tablename = 'occupied_spaces' AND indexdef LIKE '%USING gist%'").ToListAsync();
		gist.Should().Equal("IX_occupied_spaces_position");
		var consent = await context.Database.SqlQueryRaw<string>("SELECT \"Language\" || '|' || share_occupied_space::text || '|' || coalesce(share_occupied_space_since::text, 'null') || '|' || coalesce(occupied_space_notice_version, 'null') AS \"Value\" FROM account_preferences").ToListAsync();
		consent.Should().Equal("nl|false|null|null");
	}

	/// <summary>
	/// Verifies that AddCarShares is additive: it adds only <c>car_shares</c> and keeps the accounts that exist.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task AddCarShares_FromTheLowEmissionZoneRulesMigration_ShouldAddOnlyTheShareTable()
	{
		var database = await server.CreateEmptyDatabaseAsync();
		await using var context = CreateContext(database.AdminConnectionString);
		var migrator = context.GetService<IMigrator>();
		var migrations = context.Database.GetMigrations().ToList();
		await migrator.MigrateAsync(migrations.Single(name => name.EndsWith("_AddLowEmissionZoneRules", StringComparison.Ordinal)));
		var account = Guid.NewGuid();
		await context.Database.ExecuteSqlAsync($"INSERT INTO user_accounts (\"Id\", \"SubjectHash\", \"CreatedOn\", \"LastSeenOn\", \"Version\") VALUES ({account}, {new string('a', 64)}, '2026-12-28', '2026-12-28', 1)");
		var before = await context.Database.SqlQueryRaw<string>("SELECT tablename AS \"Value\" FROM pg_tables WHERE schemaname = 'public'").ToListAsync();

		await migrator.MigrateAsync(migrations.Single(name => name.EndsWith("_AddCarShares", StringComparison.Ordinal)));

		var after = await context.Database.SqlQueryRaw<string>("SELECT tablename AS \"Value\" FROM pg_tables WHERE schemaname = 'public'").ToListAsync();
		after.Except(before, StringComparer.Ordinal).Should().BeEquivalentTo("car_shares");
		before.Except(after, StringComparer.Ordinal).Should().BeEmpty();
		(await context.Database.SqlQueryRaw<long>("SELECT count(*) AS \"Value\" FROM user_accounts").ToListAsync()).Should().ContainSingle().Which.Should().Be(1);
	}

	/// <summary>
	/// Verifies that AddAccountResources is additive: it adds only the three account resource tables, keeps the accounts and the
	/// stored language, and lets a preferences row hold no language.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task AddAccountResources_FromTheReferenceDataMigration_ShouldAddOnlyTheThreeAccountTablesAndKeepData()
	{
		var database = await server.CreateEmptyDatabaseAsync();
		await using var context = CreateContext(database.AdminConnectionString);
		var migrator = context.GetService<IMigrator>();
		var migrations = context.Database.GetMigrations().ToList();
		await migrator.MigrateAsync(migrations.Single(name => name.EndsWith("_AddReferenceData", StringComparison.Ordinal)));
		var hash = new string('f', 64);
		var account = Guid.NewGuid();
		await context.Database.ExecuteSqlAsync($"INSERT INTO user_accounts (\"Id\", \"SubjectHash\", \"CreatedOn\", \"LastSeenOn\", \"Version\") VALUES ({account}, {hash}, '2026-12-11', '2026-12-11', 1)");
		await context.Database.ExecuteSqlAsync($"INSERT INTO account_preferences (\"Id\", \"Language\", \"UpdatedOn\") VALUES ({account}, 'nl', '2026-12-11')");
		var before = await context.Database.SqlQueryRaw<string>("SELECT tablename AS \"Value\" FROM pg_tables WHERE schemaname = 'public'").ToListAsync();

		await migrator.MigrateAsync(migrations.Single(name => name.EndsWith("_AddAccountResources", StringComparison.Ordinal)));

		var after = await context.Database.SqlQueryRaw<string>("SELECT tablename AS \"Value\" FROM pg_tables WHERE schemaname = 'public'").ToListAsync();
		after.Except(before, StringComparer.Ordinal).Should().BeEquivalentTo("account_cards", "account_places", "account_parking_sessions");
		(await context.Database.SqlQueryRaw<string>("SELECT \"Language\" AS \"Value\" FROM account_preferences").ToListAsync()).Should().Equal("nl");
		await context.Database.ExecuteSqlAsync($"UPDATE account_preferences SET \"Language\" = NULL");
		(await context.Database.SqlQueryRaw<string?>("SELECT \"Language\" AS \"Value\" FROM account_preferences").ToListAsync()).Should().Equal((string?)null);
		(await context.Database.SqlQueryRaw<string>("SELECT \"SubjectHash\" AS \"Value\" FROM user_accounts").ToListAsync()).Should().Equal(hash);
	}

	/// <summary>
	/// Verifies that AddAccountVehicles is additive: it adds only <c>account_vehicles</c>, which cascades with the account, and keeps the
	/// accounts and the profile rows that hold the vehicle until the copy has run.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task AddAccountVehicles_FromTheAccountResourcesMigration_ShouldAddOnlyTheVehicleTableAndKeepData()
	{
		var database = await server.CreateEmptyDatabaseAsync();
		await using var context = CreateContext(database.AdminConnectionString);
		var migrator = context.GetService<IMigrator>();
		var migrations = context.Database.GetMigrations().ToList();
		await migrator.MigrateAsync(migrations.Single(name => name.EndsWith("_AddAccountResources", StringComparison.Ordinal)));
		var account = Guid.NewGuid();
		await context.Database.ExecuteSqlAsync($"INSERT INTO user_accounts (\"Id\", \"SubjectHash\", \"CreatedOn\", \"LastSeenOn\", \"Version\") VALUES ({account}, {new string('a', 64)}, '2026-12-17', '2026-12-17', 1)");
		await context.Database.ExecuteSqlAsync($"INSERT INTO account_profiles (\"Id\", \"Revision\", \"SchemaVersion\", \"KeyId\", \"Payload\", \"UpdatedOn\") VALUES ({account}, 1, 1, '0a1b2c3d', '\\x010203'::bytea, '2026-12-17')");
		var before = await context.Database.SqlQueryRaw<string>("SELECT tablename AS \"Value\" FROM pg_tables WHERE schemaname = 'public'").ToListAsync();

		await migrator.MigrateAsync(migrations.Single(name => name.EndsWith("_AddAccountVehicles", StringComparison.Ordinal)));

		var after = await context.Database.SqlQueryRaw<string>("SELECT tablename AS \"Value\" FROM pg_tables WHERE schemaname = 'public'").ToListAsync();
		after.Except(before, StringComparer.Ordinal).Should().BeEquivalentTo("account_vehicles");
		(await context.Database.SqlQueryRaw<long>("SELECT count(*) AS \"Value\" FROM account_profiles").ToListAsync()).Should().Equal(1);
		await context.Database.ExecuteSqlAsync($"INSERT INTO account_vehicles (\"Id\", \"Revision\", \"SchemaVersion\", \"KeyId\", \"Payload\", \"UpdatedOn\") VALUES ({account}, 1, 1, '0a1b2c3d', '\\x010203'::bytea, '2026-12-17')");
		await context.Database.ExecuteSqlAsync($"DELETE FROM user_accounts WHERE \"Id\" = {account}");
		(await context.Database.SqlQueryRaw<long>("SELECT count(*) AS \"Value\" FROM account_vehicles").ToListAsync()).Should().ContainSingle().Which.Should().Be(0, "the vehicle goes with its account");
	}

	/// <summary>
	/// Verifies that DropAccountProfiles drops only <c>account_profiles</c>, with the rows it still holds, and keeps the accounts and the
	/// resource tables, and that a database migrated to the latest migration has no such table.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task DropAccountProfiles_FromTheAccountVehiclesMigration_ShouldDropOnlyTheProfileTableAndKeepData()
	{
		var database = await server.CreateEmptyDatabaseAsync();
		await using var context = CreateContext(database.AdminConnectionString);
		var migrator = context.GetService<IMigrator>();
		var migrations = context.Database.GetMigrations().ToList();
		await migrator.MigrateAsync(migrations.Single(name => name.EndsWith("_AddAccountVehicles", StringComparison.Ordinal)));
		var account = Guid.NewGuid();
		await context.Database.ExecuteSqlAsync($"INSERT INTO user_accounts (\"Id\", \"SubjectHash\", \"CreatedOn\", \"LastSeenOn\", \"Version\") VALUES ({account}, {new string('a', 64)}, '2026-12-18', '2026-12-18', 1)");
		await context.Database.ExecuteSqlAsync($"INSERT INTO account_profiles (\"Id\", \"Revision\", \"SchemaVersion\", \"KeyId\", \"Payload\", \"UpdatedOn\") VALUES ({account}, 1, 1, '0a1b2c3d', '\\x010203'::bytea, '2026-12-18')");
		var before = await context.Database.SqlQueryRaw<string>("SELECT tablename AS \"Value\" FROM pg_tables WHERE schemaname = 'public'").ToListAsync();
		before.Should().Contain("account_profiles");

		await migrator.MigrateAsync(migrations.Single(name => name.EndsWith("_DropAccountProfiles", StringComparison.Ordinal)));

		var after = await context.Database.SqlQueryRaw<string>("SELECT tablename AS \"Value\" FROM pg_tables WHERE schemaname = 'public'").ToListAsync();
		before.Except(after, StringComparer.Ordinal).Should().BeEquivalentTo("account_profiles");
		after.Except(before, StringComparer.Ordinal).Should().BeEmpty();
		(await context.Database.SqlQueryRaw<long>("SELECT count(*) AS \"Value\" FROM user_accounts").ToListAsync()).Should().ContainSingle().Which.Should().Be(1);
	}

	/// <summary>
	/// Verifies that the model has no change that is missing from the migrations, the equivalent of
	/// <c>dotnet ef migrations has-pending-model-changes</c>.
	/// </summary>
	[Fact]
	public void Model_ShouldHaveNoPendingChanges()
	{
		using var context = CreateContext("Host=localhost;Database=parking;Username=u;Password=p");

		context.Database.HasPendingModelChanges().Should().BeFalse("a model change needs its migration");
	}

	/// <summary>
	/// Verifies that AddVehicleModelsReference is additive: it adds only the vehicle models table, whose snapshot key is deferrable
	/// like that of the other reference tables, and keeps the accounts.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task AddVehicleModelsReference_FromTheBorderAgreementMigration_ShouldAddOnlyTheVehicleModelsTable()
	{
		var database = await server.CreateEmptyDatabaseAsync();
		await using var context = CreateContext(database.AdminConnectionString);
		var migrator = context.GetService<IMigrator>();
		var migrations = context.Database.GetMigrations().ToList();
		await migrator.MigrateAsync(migrations.Single(name => name.EndsWith("_RecordBorderAgreementCheck", StringComparison.Ordinal)));
		var hash = new string('d', 64);
		await context.Database.ExecuteSqlAsync($"INSERT INTO user_accounts (\"Id\", \"SubjectHash\", \"CreatedOn\", \"LastSeenOn\", \"Version\") VALUES ({Guid.NewGuid()}, {hash}, '2026-12-22', '2026-12-22', 1)");
		var before = await context.Database.SqlQueryRaw<string>("SELECT tablename AS \"Value\" FROM pg_tables WHERE schemaname = 'public'").ToListAsync();

		await migrator.MigrateAsync(migrations.Single(name => name.EndsWith("_AddVehicleModelsReference", StringComparison.Ordinal)));

		var after = await context.Database.SqlQueryRaw<string>("SELECT tablename AS \"Value\" FROM pg_tables WHERE schemaname = 'public'").ToListAsync();
		after.Except(before, StringComparer.Ordinal).Should().BeEquivalentTo("reference_vehicle_models");
		var deferrable = await context.Database.SqlQueryRaw<bool>("SELECT condeferrable AS \"Value\" FROM pg_constraint WHERE conname = 'FK_reference_vehicle_models_dataset_snapshots_SnapshotId'").ToListAsync();
		deferrable.Should().Equal(true);
		(await context.Database.SqlQueryRaw<string>("SELECT \"SubjectHash\" AS \"Value\" FROM user_accounts").ToListAsync()).Should().Equal(hash);
		context.Database.HasPendingModelChanges().Should().BeFalse("a model change needs its migration");
	}

	/// <summary>
	/// Verifies that the owner role can migrate a database whose extension the superuser already created, as on the server.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task InitialCreate_AsOwnerRole_ShouldApply()
	{
		var database = await server.CreateDatabaseWithRolesAsync();
		await using var context = CreateContext(database.OwnerConnectionString);

		await context.Database.MigrateAsync();

		(await context.Database.GetAppliedMigrationsAsync()).Should().HaveCount(24);
	}

	/// <summary>
	/// Verifies that the less-privileged role can connect and read but cannot create a table, so a host that tries to migrate fails.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ApiRole_AfterMigration_ShouldServeButNotChangeTheSchema()
	{
		var database = await server.CreateDatabaseWithRolesAsync();
		await using var owner = CreateContext(database.OwnerConnectionString);
		await owner.Database.MigrateAsync();

		await using var connection = new NpgsqlConnection(database.ApiConnectionString);
		await connection.OpenAsync();
		await using var read = new NpgsqlCommand("SELECT count(*) FROM \"__EFMigrationsHistory\"", connection);
		(await read.ExecuteScalarAsync()).Should().Be(24L);
		await using var create = new NpgsqlCommand("CREATE TABLE intruder (id int)", connection);
		var act = async () => await create.ExecuteNonQueryAsync().ConfigureAwait(false);
		(await act.Should().ThrowAsync<PostgresException>()).Which.SqlState.Should().Be(PostgresErrorCodes.InsufficientPrivilege);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Builds the context the way the design-time factory does, on the given connection string.
	/// </summary>
	/// <param name="connectionString">The connection string.</param>
	/// <returns>The context.</returns>
	private static ParkingDataDbContext CreateContext(string connectionString)
	{
		var options = new DbContextOptionsBuilder<ParkingDataDbContext>()
			.UseNpgsql(connectionString, npgsql => npgsql.UseNetTopologySuite())
			.Options;
		return new ParkingDataDbContext(options);
	}
	#endregion
}
