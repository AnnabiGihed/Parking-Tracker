using Microsoft.EntityFrameworkCore;
using Npgsql;
using ParkingTracker.Testing.PostgreSql;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Tests.Features.Shared.Database;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Tests for the rights that <c>deploy/sql/roles.sql</c> gives the API role (ADR-0010, ADR-0012) on a migrated PostGIS
///              database: the tests run the part of the file that follows the <c>\connect</c> line, as the superuser. Today the
///              role holds the default grant on every table the owner creates, so it can read the parking data and write the outbox
///              and inbox, and running the file again changes nothing. Narrowing comes with the jobs host.
/// </summary>
[Collection(PostgisServerGroup.Name)]
public sealed class ApiRolePrivilegesTests
{
	#region Constants
	/// <summary>
	/// The line of <c>roles.sql</c> after which the statements apply to the application database.
	/// </summary>
	private const string ConnectLine = "\\connect parkingdata";
	#endregion

	#region Static Instances
	/// <summary>
	/// The tables that hold parking data and are written by the Jobs host only.
	/// </summary>
	private static readonly string[] ParkingDataTables =
	[
		"coverage_areas", "published_datasets", "refresh_runs", "source_fetches", "dataset_snapshots",
		"zone_surfaces", "reserved_spaces", "sector_mailles", "address_points", "parking_rules", "works", "car_parks", "charging_points", "official_documents",
	];

	/// <summary>
	/// The outbox and inbox tables of the unit of work.
	/// </summary>
	private static readonly string[] OutboxTables = ["OutboxMessages", "OutboxMessageConsumers"];
	#endregion

	#region Fields
	/// <summary>
	/// The shared server.
	/// </summary>
	private readonly PostgisServer server;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="ApiRolePrivilegesTests"/> class.
	/// </summary>
	/// <param name="server">The shared server.</param>
	public ApiRolePrivilegesTests(PostgisServer server)
	{
		this.server = server;
	}
	#endregion

	#region Privilege Tests
	/// <summary>
	/// Verifies that the API role can read every parking data table, through the privilege and through a statement it runs.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ApiRole_OnParkingDataTables_ShouldRead()
	{
		var database = await MigrateAndApplyPolicyAsync();

		foreach (var table in ParkingDataTables)
		{
			(await PrivilegesOfAsync(database, table)).Should().Contain("SELECT", $"{table} is read by the API");
		}

		using var connection = new NpgsqlConnection(database.ApiConnectionString);
		await connection.OpenAsync();
		(await ScalarAsync(connection, "SELECT count(*) FROM zone_surfaces")).Should().Be(0L);
	}

	/// <summary>
	/// Verifies that the API role can insert, read and update the outbox and inbox, which it writes with the aggregates.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ApiRole_OnTheOutboxTables_ShouldInsertReadAndUpdate()
	{
		var database = await MigrateAndApplyPolicyAsync();

		foreach (var table in OutboxTables)
		{
			(await PrivilegesOfAsync(database, table)).Split(',').Should().Contain(["INSERT", "SELECT", "UPDATE"], $"{table} is written by the API");
		}
	}

	/// <summary>
	/// Verifies that running the policy a second time leaves the same rights.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Policy_AppliedTwice_ShouldLeaveTheSameRights()
	{
		var database = await MigrateAndApplyPolicyAsync();
		var before = await PrivilegesOfAsync(database, "works");

		await RunPolicyAsync(database);

		(await PrivilegesOfAsync(database, "works")).Should().Be(before);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Makes a database laid out like the server, migrates it as the owner and applies the roles file policy.
	/// </summary>
	/// <returns>The database.</returns>
	private async Task<TestDatabase> MigrateAndApplyPolicyAsync()
	{
		var database = await server.CreateDatabaseWithRolesAsync().ConfigureAwait(false);
		using (var context = ParkingDataTestSupport.CreateContext(database.OwnerConnectionString))
		{
			await context.Database.MigrateAsync().ConfigureAwait(false);
		}

		await RunPolicyAsync(database).ConfigureAwait(false);
		return database;
	}

	/// <summary>
	/// Runs the statements of <c>roles.sql</c> that follow the connect line, as the superuser.
	/// </summary>
	/// <param name="database">The database to run them in.</param>
	/// <returns>A task that completes when the statements have run.</returns>
	private static async Task RunPolicyAsync(TestDatabase database)
	{
		var file = await File.ReadAllTextAsync("roles.sql").ConfigureAwait(false);
		var start = file.IndexOf(ConnectLine, StringComparison.Ordinal);
		start.Should().BeGreaterThan(0, "roles.sql connects to the application database before its grants");
		var script = file[(start + ConnectLine.Length)..];
		using var connection = new NpgsqlConnection(database.AdminConnectionString);
		await connection.OpenAsync().ConfigureAwait(false);
		using var command = new NpgsqlCommand(script, connection);
		_ = await command.ExecuteNonQueryAsync().ConfigureAwait(false);
	}

	/// <summary>
	/// Lists the privileges the API role holds on a table, as sorted comma-separated names.
	/// </summary>
	/// <param name="database">The database.</param>
	/// <param name="table">The table name.</param>
	/// <returns>The names, such as <c>INSERT,SELECT</c>; empty when it holds none.</returns>
	private static async Task<string> PrivilegesOfAsync(TestDatabase database, string table)
	{
		using var connection = new NpgsqlConnection(database.AdminConnectionString);
		await connection.OpenAsync().ConfigureAwait(false);
		using var command = new NpgsqlCommand(
			"SELECT coalesce(string_agg(p, ',' ORDER BY p), '') FROM unnest(ARRAY['SELECT','INSERT','UPDATE','DELETE','TRUNCATE','REFERENCES','TRIGGER']) AS p"
			+ " WHERE has_table_privilege('pt_api', format('public.%I', @table), p)",
			connection);
		command.Parameters.AddWithValue("table", table);
		return (string)(await command.ExecuteScalarAsync().ConfigureAwait(false))!;
	}

	/// <summary>
	/// Runs one statement and returns its first value.
	/// </summary>
	/// <param name="connection">The open connection.</param>
	/// <param name="statement">The statement.</param>
	/// <returns>The first value, or <see langword="null"/>.</returns>
	private static async Task<object?> ScalarAsync(NpgsqlConnection connection, string statement)
	{
		using var command = new NpgsqlCommand(statement, connection);
		return await command.ExecuteScalarAsync().ConfigureAwait(false);
	}
	#endregion
}
