using Microsoft.EntityFrameworkCore;
using Npgsql;
using ParkingTracker.Testing.PostgreSql;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Tests.Features.Shared.Database;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Tests for the server policy of <c>deploy/sql/roles.sql</c> and <c>deploy/sql/grants.sql</c> (ADR-0010, ADR-0012,
///              ADR-0035) on a migrated PostGIS database: the tests apply them as the superuser, the way the deploy script does, on
///              a database that starts with the broad default grants of the test server, so they also prove that the policy takes
///              them away. The rights are read with <c>has_table_privilege</c>: the API serves the parking data and changes only what
///              the admin endpoints change (schedules, the published datasets, the snapshots) and writes the outbox without ever
///              changing a message, the jobs role holds exactly what the start-up work and the outbox need and owns the
///              hangfire schema, the shadow role reads the published data and writes only its own table, and every table a migration adds needs a decision in the file.
/// </summary>
[Collection(PostgisServerGroup.Name)]
public sealed class ServerGrantsTests
{
	#region Static Instances
	/// <summary>
	/// The tables that hold accounts and are written by the API.
	/// </summary>
	private static readonly string[] AccountTables = ["user_accounts", "device_sessions", "sign_in_challenges", "erasure_log", "account_preferences", "account_cards", "account_places", "account_vehicles", "account_parking_sessions", "occupied_spaces", "car_shares"];

	/// <summary>
	/// The tables that hold parking data and are only read by the API.
	/// </summary>
	private static readonly string[] ReadOnlyParkingDataTables =
	[
		"refresh_runs", "source_fetches",
		"zone_surfaces", "reserved_spaces", "sector_mailles", "address_points", "parking_rules", "works", "car_parks", "charging_points", "official_documents", "area_outlines",
		"reference_municipalities", "reference_city_sectors", "reference_tolerance_sectors", "reference_vehicle_makes", "reference_vehicle_models", "reference_lez_rules",
		"availability_segments",
	];

	/// <summary>
	/// The rights of the API role on the tables the admin and courier endpoints change, by table.
	/// </summary>
	private static readonly Dictionary<string, string> ApiAdminRights = new(StringComparer.Ordinal)
	{
		["coverage_areas"] = "SELECT,UPDATE",
		["published_datasets"] = "INSERT,SELECT,UPDATE",
		["dataset_snapshots"] = "DELETE,SELECT,UPDATE",
		["OutboxMessages"] = "INSERT",
		["OutboxMessageConsumers"] = "INSERT,SELECT",
		["city_document_uploads"] = "INSERT,SELECT,UPDATE",
	};

	/// <summary>
	/// The tables of spot availability the API writes, with its rights: it raises counters and totals with an upsert and never deletes (ADR-0045).
	/// </summary>
	private static readonly string[] ApiCountTables = ["availability_counts", "availability_daily_totals"];

	/// <summary>
	/// The tables the shadow role reads, the published data and what it hangs from; it writes none of them.
	/// </summary>
	private static readonly string[] ShadowReadTables =
	[
		"coverage_areas", "published_datasets", "dataset_snapshots",
		"zone_surfaces", "reserved_spaces", "sector_mailles", "address_points", "parking_rules", "works", "car_parks", "charging_points", "official_documents", "area_outlines",
	];

	/// <summary>
	/// The rights of the jobs role, by table; every other table gives it nothing.
	/// </summary>
	private static readonly Dictionary<string, string> JobsRights = new(StringComparer.Ordinal)
	{
		["coverage_areas"] = "INSERT,SELECT,UPDATE",
		["published_datasets"] = "INSERT,SELECT,UPDATE",
		["refresh_runs"] = "DELETE,INSERT,SELECT,UPDATE",
		["dataset_snapshots"] = "DELETE,INSERT,SELECT,UPDATE",
		["source_fetches"] = "INSERT,SELECT",
		["parking_rules"] = "INSERT",
		["works"] = "INSERT",
		["car_parks"] = "INSERT",
		["charging_points"] = "INSERT",
		["area_outlines"] = "INSERT",
		["sector_mailles"] = "INSERT",
		["zone_surfaces"] = "INSERT,SELECT",
		["availability_segments"] = "DELETE,INSERT,SELECT,UPDATE",
		["availability_counts"] = "DELETE,SELECT",
		["availability_daily_totals"] = "DELETE,SELECT",
		["reserved_spaces"] = "INSERT",
		["address_points"] = "INSERT",
		["official_documents"] = "INSERT",
		["city_document_uploads"] = "DELETE,SELECT",
		["occupied_spaces"] = "DELETE,SELECT",
		["reference_municipalities"] = "INSERT",
		["reference_city_sectors"] = "INSERT,SELECT",
		["reference_tolerance_sectors"] = "INSERT,SELECT",
		["reference_vehicle_makes"] = "INSERT,SELECT",
		["reference_vehicle_models"] = "INSERT",
		["reference_lez_rules"] = "INSERT",
		["OutboxMessages"] = "INSERT,SELECT,UPDATE",
		["OutboxMessageConsumers"] = "INSERT,SELECT",
	};
	#endregion

	#region Fields
	/// <summary>
	/// The shared server.
	/// </summary>
	private readonly PostgisServer server;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="ServerGrantsTests"/> class.
	/// </summary>
	/// <param name="server">The shared server.</param>
	public ServerGrantsTests(PostgisServer server)
	{
		this.server = server;
	}
	#endregion

	#region API Role Tests
	/// <summary>
	/// Verifies that the API role reads, inserts, updates and deletes the account tables.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ApiRole_OnAccountTables_ShouldSelectInsertUpdateDelete()
	{
		var database = await MigrateAndApplyPolicyAsync();

		foreach (var table in AccountTables)
		{
			(await PrivilegesOfAsync(database, PostgisServer.ApiRole, table)).Should().Be("DELETE,INSERT,SELECT,UPDATE", table);
		}
	}

	/// <summary>
	/// Verifies that the API role only reads the parking data tables the admin endpoints do not change, and that it can run a read as itself.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ApiRole_OnParkingDataTables_ShouldOnlySelect()
	{
		var database = await MigrateAndApplyPolicyAsync();

		foreach (var table in ReadOnlyParkingDataTables)
		{
			(await PrivilegesOfAsync(database, PostgisServer.ApiRole, table)).Should().Be("SELECT", table);
		}

		using var connection = new NpgsqlConnection(database.ApiConnectionString);
		await connection.OpenAsync();
		using var command = new NpgsqlCommand("SELECT count(*) FROM zone_surfaces", connection);
		(await command.ExecuteScalarAsync()).Should().Be(0L);
	}

	/// <summary>
	/// Verifies that the API role raises the counters and the totals of spot availability (select, insert, update) and cannot delete
	/// them: the hourly job of the jobs role does.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ApiRole_OnTheAvailabilityCountTables_ShouldSelectInsertAndUpdateButNotDelete()
	{
		var database = await MigrateAndApplyPolicyAsync();

		foreach (var table in ApiCountTables)
		{
			(await PrivilegesOfAsync(database, PostgisServer.ApiRole, table)).Should().Be("INSERT,SELECT,UPDATE", table);
		}
	}

	/// <summary>
	/// Verifies that the jobs role cannot write a count: it holds select and delete on the counters and the totals, nothing else.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task JobsRole_OnTheAvailabilityCountTables_ShouldSelectAndDeleteButNeverInsertOrUpdate()
	{
		var database = await MigrateAndApplyPolicyAsync();

		foreach (var table in ApiCountTables)
		{
			(await PrivilegesOfAsync(database, PostgisServer.JobsRole, table)).Should().Be("DELETE,SELECT", table);
		}
	}

	/// <summary>
	/// Verifies that the API role holds exactly the rights of the admin endpoints on the tables they change: no right to delete a
	/// published dataset or to change an outbox message.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ApiRole_OnTheTablesTheAdminEndpointsChange_ShouldHoldExactlyTheAdminRights()
	{
		var database = await MigrateAndApplyPolicyAsync();

		foreach (var (table, rights) in ApiAdminRights)
		{
			(await PrivilegesOfAsync(database, PostgisServer.ApiRole, table)).Should().Be(rights, table);
		}
	}

	/// <summary>
	/// Verifies that the API role can write the outbox as itself, the way a unit of work saves an admin change.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ApiRole_InsertingAnOutboxMessage_ShouldBeAllowedAndUpdatingItRefused()
	{
		var database = await MigrateAndApplyPolicyAsync();
		using var connection = new NpgsqlConnection(database.ApiConnectionString);
		await connection.OpenAsync();
		using var insert = new NpgsqlCommand(
			"INSERT INTO \"OutboxMessages\" (\"Id\", \"Payload\", \"EventType\", \"CreatedAtUtc\", \"RetryCount\", \"Processed\", \"Kind\") VALUES (gen_random_uuid(), '{}', 'X', now(), 0, false, 0)",
			connection);
		(await insert.ExecuteNonQueryAsync()).Should().Be(1);
		using var update = new NpgsqlCommand("UPDATE \"OutboxMessages\" SET \"Processed\" = true", connection);

		var act = async () => await update.ExecuteNonQueryAsync().ConfigureAwait(false);

		(await act.Should().ThrowAsync<PostgresException>()).Which.SqlState.Should().Be(PostgresErrorCodes.InsufficientPrivilege);
	}
	#endregion

	#region Jobs Role Tests
	/// <summary>
	/// Verifies that the jobs role holds exactly the rights of the refresh pipeline and the outbox, and nothing on any other table.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task JobsRole_ShouldHaveExactlyTheRefreshPipelineAndOutboxRights()
	{
		var database = await MigrateAndApplyPolicyAsync();

		foreach (var table in await ApplicationTablesAsync(database))
		{
			var expected = JobsRights.GetValueOrDefault(table, string.Empty);
			(await PrivilegesOfAsync(database, PostgisServer.JobsRole, table)).Should().Be(expected, table);
		}
	}

	/// <summary>
	/// Verifies that the jobs role is refused on the account tables.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task JobsRole_OnAccountTables_ShouldBeRefused()
	{
		var database = await MigrateAndApplyPolicyAsync();
		using var connection = new NpgsqlConnection(database.JobsConnectionString);
		await connection.OpenAsync();
		using var command = new NpgsqlCommand("SELECT 1 FROM user_accounts", connection);

		var act = async () => await command.ExecuteScalarAsync().ConfigureAwait(false);

		(await act.Should().ThrowAsync<PostgresException>()).Which.SqlState.Should().Be(PostgresErrorCodes.InsufficientPrivilege);
	}

	/// <summary>
	/// Verifies that the jobs role cannot create a table in the public schema.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task JobsRole_ShouldNotCreateInPublic()
	{
		var database = await MigrateAndApplyPolicyAsync();
		using var connection = new NpgsqlConnection(database.JobsConnectionString);
		await connection.OpenAsync();
		using var command = new NpgsqlCommand("CREATE TABLE public.x (i int)", connection);

		var act = async () => await command.ExecuteNonQueryAsync().ConfigureAwait(false);

		(await act.Should().ThrowAsync<PostgresException>()).Which.SqlState.Should().Be(PostgresErrorCodes.InsufficientPrivilege);
	}

	/// <summary>
	/// Verifies that the hangfire schema is owned by the jobs role, which can then install its tables there.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task JobsRole_ShouldOwnTheHangfireSchema()
	{
		var database = await MigrateAndApplyPolicyAsync();

		(await ScalarAsync(database, "SELECT nspowner::regrole::text FROM pg_namespace WHERE nspname = 'hangfire'")).Should().Be("pt_jobs");
		using var connection = new NpgsqlConnection(database.JobsConnectionString);
		await connection.OpenAsync();
		using var command = new NpgsqlCommand("CREATE TABLE hangfire.probe (i int)", connection);
		(await command.ExecuteNonQueryAsync()).Should().Be(-1);
	}
	#endregion

	#region Shadow Role Tests
	/// <summary>
	/// Verifies that the shadow role reads exactly the published-data tables and nothing else of the public schema, and that it
	/// has no right to write any table of it: it cannot touch the published data it compares.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ShadowRole_ShouldOnlyReadThePublishedDataTablesAndWriteNoPublicTable()
	{
		var database = await MigrateAndApplyPolicyAsync();

		foreach (var table in await ApplicationTablesAsync(database))
		{
			var expected = ShadowReadTables.Contains(table, StringComparer.Ordinal) ? "SELECT" : string.Empty;
			(await PrivilegesOfAsync(database, PostgisServer.ShadowRole, table)).Should().Be(expected, table);
		}
	}

	/// <summary>
	/// Verifies that the shadow role can read and insert in its own table, can neither change nor delete a row there, and can
	/// create nothing in the schema.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ShadowRole_OnItsOwnTable_ShouldSelectAndInsertOnly()
	{
		var database = await MigrateAndApplyPolicyAsync();

		(await ScalarAsync(database, "SELECT has_schema_privilege('pt_shadow', 'shadow', 'USAGE')")).Should().Be(true);
		(await ScalarAsync(database, "SELECT has_schema_privilege('pt_shadow', 'shadow', 'CREATE')")).Should().Be(false);
		foreach (var (privilege, expected) in new[] { ("SELECT", true), ("INSERT", true), ("UPDATE", false), ("DELETE", false), ("TRUNCATE", false) })
		{
			(await ScalarAsync(database, $"SELECT has_table_privilege('pt_shadow', 'shadow.comparisons', '{privilege}')")).Should().Be(expected, privilege);
		}

		(await ScalarAsync(database, "SELECT has_schema_privilege('pt_api', 'shadow', 'USAGE') OR has_schema_privilege('pt_jobs', 'shadow', 'USAGE')")).Should().Be(false, "only the shadow role reads its table");
	}

	/// <summary>
	/// Verifies that <c>roles.sql</c> lets the shadow role sign in, with a limit of two connections; the test server creates its
	/// own roles, so the text of the file is what can be checked here.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task RolesFile_ShouldLetTheShadowRoleSignInWithAConnectionLimitOfTwo()
	{
		var roles = await File.ReadAllTextAsync("roles.sql");

		roles.Should().Contain("ALTER ROLE pt_shadow LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE CONNECTION LIMIT 2");
		roles.Should().NotContain("ALTER ROLE pt_shadow NOLOGIN");
	}
	#endregion

	#region Policy Tests
	/// <summary>
	/// Verifies that every table of the application, except the migration history, gives a right to the API or the jobs role. A
	/// migration that adds a table without a decision in <c>grants.sql</c> fails here.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task EveryPublicTable_ShouldGiveARightToAnApplicationRole()
	{
		var database = await MigrateAndApplyPolicyAsync();

		foreach (var table in (await ApplicationTablesAsync(database)).Where(table => !string.Equals(table, "__EFMigrationsHistory", StringComparison.Ordinal)))
		{
			var api = await PrivilegesOfAsync(database, PostgisServer.ApiRole, table);
			var jobs = await PrivilegesOfAsync(database, PostgisServer.JobsRole, table);
			(api.Length + jobs.Length).Should().BeGreaterThan(0, $"{table} needs a decision in grants.sql");
		}
	}

	/// <summary>
	/// Verifies that the policy takes away the default grants a database had before it, so a table the owner adds later is not
	/// readable by the API until the grants file names it.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Grants_OnADatabaseWithTheOldDefaultPrivileges_ShouldRemoveThem()
	{
		var database = await MigrateAndApplyPolicyAsync();
		using (var connection = new NpgsqlConnection(database.OwnerConnectionString))
		{
			await connection.OpenAsync();
			using var command = new NpgsqlCommand("CREATE TABLE public.added (i int)", connection);
			_ = await command.ExecuteNonQueryAsync();
		}

		(await PrivilegesOfAsync(database, PostgisServer.ApiRole, "added")).Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that running the policy a second time leaves the same rights on every role and table.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Policy_AppliedTwice_ShouldLeaveTheSameRights()
	{
		var database = await MigrateAndApplyPolicyAsync();
		var before = await SnapshotAsync(database);

		await ApplyPolicyAsync(database);

		(await SnapshotAsync(database)).Should().Equal(before);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Makes a database laid out like the server, migrates it as the owner and applies the policy.
	/// </summary>
	/// <returns>The database.</returns>
	private async Task<TestDatabase> MigrateAndApplyPolicyAsync()
	{
		var database = await server.CreateDatabaseWithRolesAsync().ConfigureAwait(false);
		using (var context = ParkingDataTestSupport.CreateContext(database.OwnerConnectionString))
		{
			await context.Database.MigrateAsync().ConfigureAwait(false);
		}

		await ApplyPolicyAsync(database).ConfigureAwait(false);
		return database;
	}

	/// <summary>
	/// Applies <c>roles.sql</c> (after its connect line) and <c>grants.sql</c> as the superuser.
	/// </summary>
	/// <param name="database">The database.</param>
	/// <returns>A task that completes when both files have run.</returns>
	private async Task ApplyPolicyAsync(TestDatabase database)
	{
		var roles = await File.ReadAllTextAsync("roles.sql").ConfigureAwait(false);
		var grants = await File.ReadAllTextAsync("grants.sql").ConfigureAwait(false);
		await server.ApplyServerPolicyAsync(database, roles, grants).ConfigureAwait(false);
	}

	/// <summary>
	/// Lists the tables the owner created in the public schema, which is every table of the application and none of PostGIS.
	/// </summary>
	/// <param name="database">The database.</param>
	/// <returns>The table names.</returns>
	private static async Task<List<string>> ApplicationTablesAsync(TestDatabase database)
	{
		using var connection = new NpgsqlConnection(database.AdminConnectionString);
		await connection.OpenAsync().ConfigureAwait(false);
		using var command = new NpgsqlCommand("SELECT tablename FROM pg_tables WHERE schemaname = 'public' AND tableowner = 'pt_owner' ORDER BY tablename", connection);
		var tables = new List<string>();
		using var reader = await command.ExecuteReaderAsync().ConfigureAwait(false);
		while (await reader.ReadAsync().ConfigureAwait(false))
		{
			tables.Add(reader.GetString(0));
		}

		return tables;
	}

	/// <summary>
	/// Lists the privileges a role holds on a table, as sorted comma-separated names.
	/// </summary>
	/// <param name="database">The database.</param>
	/// <param name="role">The role.</param>
	/// <param name="table">The table name.</param>
	/// <returns>The names, such as <c>INSERT,SELECT</c>; empty when it holds none.</returns>
	private static async Task<string> PrivilegesOfAsync(TestDatabase database, string role, string table)
	{
		using var connection = new NpgsqlConnection(database.AdminConnectionString);
		await connection.OpenAsync().ConfigureAwait(false);
		using var command = new NpgsqlCommand(
			"SELECT coalesce(string_agg(p, ',' ORDER BY p), '') FROM unnest(ARRAY['SELECT','INSERT','UPDATE','DELETE','TRUNCATE','REFERENCES','TRIGGER']) AS p"
			+ " WHERE has_table_privilege(@role, format('public.%I', @table), p)",
			connection);
		command.Parameters.AddWithValue("role", role);
		command.Parameters.AddWithValue("table", table);
		return (string)(await command.ExecuteScalarAsync().ConfigureAwait(false))!;
	}

	/// <summary>
	/// Reads the rights of every application role on every application table.
	/// </summary>
	/// <param name="database">The database.</param>
	/// <returns>One line per role and table, such as <c>pt_api:works:SELECT</c>.</returns>
	private static async Task<List<string>> SnapshotAsync(TestDatabase database)
	{
		var lines = new List<string>();
		foreach (var role in new[] { PostgisServer.ApiRole, PostgisServer.JobsRole, PostgisServer.ShadowRole })
		{
			foreach (var table in await ApplicationTablesAsync(database).ConfigureAwait(false))
			{
				lines.Add($"{role}:{table}:{await PrivilegesOfAsync(database, role, table).ConfigureAwait(false)}");
			}
		}

		return lines;
	}

	/// <summary>
	/// Runs one statement as the superuser and returns its first value.
	/// </summary>
	/// <param name="database">The database.</param>
	/// <param name="statement">The statement.</param>
	/// <returns>The first value, or <see langword="null"/>.</returns>
	private static async Task<object?> ScalarAsync(TestDatabase database, string statement)
	{
		using var connection = new NpgsqlConnection(database.AdminConnectionString);
		await connection.OpenAsync().ConfigureAwait(false);
		using var command = new NpgsqlCommand(statement, connection);
		return await command.ExecuteScalarAsync().ConfigureAwait(false);
	}
	#endregion
}
