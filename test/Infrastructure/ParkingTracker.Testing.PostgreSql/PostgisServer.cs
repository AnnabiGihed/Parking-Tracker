using System.Data.Common;
using System.Globalization;
using Testcontainers.PostgreSql;
using Xunit;

namespace ParkingTracker.Testing.PostgreSql;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : A throw-away PostgreSQL server with PostGIS for the tests that need the real database (ADR-0025). It creates the two
///              roles the server has: an owner that migrates and a less-privileged role that the API serves with, so a test that
///              forgets a grant fails here and not in production. The jobs role, the read-only role of the Hangfire dashboard and the shadow role (which cannot sign in) exist
///              too, and the server policy of <c>roles.sql</c> and <c>grants.sql</c> can be applied to a database. Each test takes its own database, so tests do not share state.
///              The role passwords are generated for the run; nothing secret is stored.
/// </summary>
public sealed class PostgisServer : IAsyncLifetime
{
	#region Constants
	/// <summary>
	/// The image of the server, the same line as the local AppHost.
	/// </summary>
	public const string Image = "postgis/postgis:17-3.5";

	/// <summary>
	/// The name of the owner role.
	/// </summary>
	public const string OwnerRole = "pt_owner";

	/// <summary>
	/// The name of the less-privileged role.
	/// </summary>
	public const string ApiRole = "pt_api";

	/// <summary>
	/// The name of the role of the jobs host.
	/// </summary>
	public const string JobsRole = "pt_jobs";

	/// <summary>
	/// The name of the role of the shadow comparison, which cannot sign in yet.
	/// </summary>
	public const string ShadowRole = "pt_shadow";

	/// <summary>
	/// The name of the read-only role of the Hangfire dashboard in the admin app.
	/// </summary>
	public const string AdminHangfireRole = "pt_admin_hangfire";

	/// <summary>
	/// The line of <c>roles.sql</c> after which the statements apply to the application database.
	/// </summary>
	private const string ConnectLine = "\\connect parkingdata";

	/// <summary>
	/// How many seconds an idle pooled connection to a test database stays open.
	/// </summary>
	private const int IdleLifetimeSeconds = 2;

	/// <summary>
	/// How many seconds pass between two checks of the pools for idle connections to close.
	/// </summary>
	private const int PruningIntervalSeconds = 1;
	#endregion

	#region Fields
	/// <summary>
	/// The container of the server.
	/// </summary>
	private readonly PostgreSqlContainer container = new PostgreSqlBuilder(Image).Build();

	/// <summary>
	/// The generated password of the owner role.
	/// </summary>
	private readonly string ownerPassword = Guid.NewGuid().ToString("N");

	/// <summary>
	/// The generated password of the less-privileged role.
	/// </summary>
	private readonly string apiPassword = Guid.NewGuid().ToString("N");

	/// <summary>
	/// The generated password of the jobs role.
	/// </summary>
	private readonly string jobsPassword = Guid.NewGuid().ToString("N");

	/// <summary>
	/// The generated password of the read-only role of the Hangfire dashboard.
	/// </summary>
	private readonly string adminHangfirePassword = Guid.NewGuid().ToString("N");

	/// <summary>
	/// The number of databases made so far, used to give each a unique name.
	/// </summary>
	private int databaseCounter;
	#endregion

	#region Public Methods
	/// <summary>
	/// Creates an empty database owned by the superuser, without the PostGIS extension and without roles.
	/// </summary>
	/// <returns>The new database; the role strings are empty.</returns>
	public async Task<TestDatabase> CreateEmptyDatabaseAsync()
	{
		var name = NextName();
		await RunSqlAsync("postgres", $"CREATE DATABASE {name};").ConfigureAwait(false);
		return new TestDatabase(name, Connect(name, "postgres", "postgres"), string.Empty, string.Empty, string.Empty);
	}

	/// <summary>
	/// Creates a database laid out like the server: owned by the owner role, with the PostGIS extension created by the
	/// superuser (PostGIS is not a trusted extension, so the owner cannot create it), and with the grants the API role needs on
	/// what the owner creates later.
	/// </summary>
	/// <returns>The new database with the connection strings of all three users.</returns>
	public async Task<TestDatabase> CreateDatabaseWithRolesAsync()
	{
		var name = NextName();
		await RunSqlAsync("postgres", $"CREATE DATABASE {name} OWNER {OwnerRole};").ConfigureAwait(false);
		await RunSqlAsync(name, "CREATE EXTENSION postgis;").ConfigureAwait(false);
		await RunSqlAsync(
			name,
			$"REVOKE ALL ON DATABASE {name} FROM PUBLIC; GRANT CONNECT ON DATABASE {name} TO {ApiRole}, {JobsRole}, {ShadowRole}, {AdminHangfireRole}; GRANT USAGE ON SCHEMA public TO {ApiRole};"
			+ $" ALTER DEFAULT PRIVILEGES FOR ROLE {OwnerRole} IN SCHEMA public GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO {ApiRole};"
			+ $" ALTER DEFAULT PRIVILEGES FOR ROLE {OwnerRole} IN SCHEMA public GRANT USAGE, SELECT ON SEQUENCES TO {ApiRole};").ConfigureAwait(false);
		return new TestDatabase(
			name,
			Connect(name, "postgres", "postgres"),
			Connect(name, OwnerRole, ownerPassword),
			Connect(name, ApiRole, apiPassword),
			Connect(name, JobsRole, jobsPassword));
	}

	/// <summary>
	/// Builds the connection string of the read-only role of the Hangfire dashboard to a database of the container.
	/// </summary>
	/// <param name="database">The database made with roles.</param>
	/// <returns>The connection string.</returns>
	public string ConnectAsAdminHangfire(TestDatabase database)
	{
		ArgumentNullException.ThrowIfNull(database);
		return Connect(database.Name, AdminHangfireRole, adminHangfirePassword);
	}

	/// <summary>
	/// Applies the policy of the server to a database made with roles: the part of <c>roles.sql</c> that follows its connect line,
	/// then <c>grants.sql</c> whole, both as the superuser, the way <c>pt-deploy-root</c> runs them. A database made by
	/// <see cref="CreateDatabaseWithRolesAsync"/> keeps the broad default grants of the API role until this runs.
	/// </summary>
	/// <param name="database">The migrated database.</param>
	/// <param name="rolesSql">The text of <c>roles.sql</c>.</param>
	/// <param name="grantsSql">The text of <c>grants.sql</c>.</param>
	/// <returns>A task that completes when both scripts have run.</returns>
	/// <exception cref="InvalidOperationException">The connect line is missing, or a script failed; the message holds the server's answer.</exception>
	public async Task ApplyServerPolicyAsync(TestDatabase database, string rolesSql, string grantsSql)
	{
		ArgumentNullException.ThrowIfNull(database);
		ArgumentNullException.ThrowIfNull(rolesSql);
		ArgumentNullException.ThrowIfNull(grantsSql);
		var start = rolesSql.IndexOf(ConnectLine, StringComparison.Ordinal);
		if (start < 0)
		{
			throw new InvalidOperationException("roles.sql has no connect line to the application database.");
		}

		foreach (var script in new[] { rolesSql[(start + ConnectLine.Length)..], grantsSql })
		{
			var (exitCode, stderr) = await RunPsqlAsync(database, script, new Dictionary<string, string>(StringComparer.Ordinal)).ConfigureAwait(false);
			if (exitCode != 0)
			{
				throw new InvalidOperationException($"The test server refused the policy: {stderr}");
			}
		}
	}

	/// <summary>
	/// Runs a SQL text as the superuser in a database through <c>psql</c> with <c>ON_ERROR_STOP</c>, the way the server scripts do.
	/// The text is copied into the container as a file, because the container exec takes no standard input.
	/// </summary>
	/// <param name="database">The database to run in.</param>
	/// <param name="sql">The SQL text.</param>
	/// <param name="variables">The psql variables to set.</param>
	/// <returns>The exit code and the standard error of <c>psql</c>.</returns>
	public async Task<(long? ExitCode, string Stderr)> RunPsqlAsync(TestDatabase database, string sql, IReadOnlyDictionary<string, string> variables)
	{
		ArgumentNullException.ThrowIfNull(database);
		ArgumentNullException.ThrowIfNull(sql);
		ArgumentNullException.ThrowIfNull(variables);
		var path = $"/tmp/{Guid.NewGuid():N}.sql";
		await container.CopyAsync(System.Text.Encoding.UTF8.GetBytes(sql), path).ConfigureAwait(false);
		var command = new List<string> { "psql", "--username", "postgres", "--dbname", database.Name, "--set", "ON_ERROR_STOP=1" };
		foreach (var (key, value) in variables)
		{
			command.Add("--set");
			command.Add($"{key}={value}");
		}

		command.Add("--quiet");
		command.Add("--file");
		command.Add(path);
		var result = await container.ExecAsync(command).ConfigureAwait(false);
		return (result.ExitCode, result.Stderr);
	}
	#endregion

	#region IAsyncLifetime Implementation
	/// <inheritdoc />
	public async Task InitializeAsync()
	{
		await container.StartAsync().ConfigureAwait(false);
		await RunSqlAsync(
			"postgres",
			$"CREATE ROLE {OwnerRole} LOGIN NOSUPERUSER PASSWORD '{ownerPassword}'; CREATE ROLE {ApiRole} LOGIN NOSUPERUSER PASSWORD '{apiPassword}';"
			+ $" CREATE ROLE {JobsRole} LOGIN NOSUPERUSER PASSWORD '{jobsPassword}'; CREATE ROLE {ShadowRole} NOLOGIN NOSUPERUSER; CREATE ROLE {AdminHangfireRole} LOGIN NOSUPERUSER PASSWORD '{adminHangfirePassword}';").ConfigureAwait(false);
	}

	/// <inheritdoc />
	public async Task DisposeAsync()
	{
		await container.DisposeAsync().ConfigureAwait(false);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Builds a unique database name for the run.
	/// </summary>
	/// <returns>A name that is a valid unquoted identifier.</returns>
	private string NextName()
	{
		return string.Create(CultureInfo.InvariantCulture, $"parking_test_{Interlocked.Increment(ref databaseCounter)}");
	}

	/// <summary>
	/// Builds the connection string of one user to one database of the container.
	/// </summary>
	/// <param name="database">The database name.</param>
	/// <param name="user">The user name.</param>
	/// <param name="password">The password of the user.</param>
	/// <returns>The connection string.</returns>
	private string Connect(string database, string user, string password)
	{
		var builder = new DbConnectionStringBuilder { ConnectionString = container.GetConnectionString() };
		builder["Database"] = database;
		builder["Username"] = user;
		builder["Password"] = password;

		// Every test gets its own database, so every connection string gets its own pool. Npgsql keeps idle connections for
		// five minutes by default, and the idle pools of finished tests would add up past the server's 100 connections.
		builder["Connection Idle Lifetime"] = IdleLifetimeSeconds;
		builder["Connection Pruning Interval"] = PruningIntervalSeconds;
		return builder.ConnectionString;
	}

	/// <summary>
	/// Runs one SQL text as the superuser in the given database and fails the test run when it does not succeed.
	/// </summary>
	/// <param name="database">The database to run in.</param>
	/// <param name="sql">The SQL text.</param>
	/// <returns>A task that completes when the statement has run.</returns>
	/// <exception cref="InvalidOperationException">The statement failed; the message holds the server's answer.</exception>
	private async Task RunSqlAsync(string database, string sql)
	{
		var result = await container.ExecAsync(["psql", "--username", "postgres", "--dbname", database, "--set", "ON_ERROR_STOP=1", "--command", sql]).ConfigureAwait(false);
		if (result.ExitCode != 0)
		{
			throw new InvalidOperationException($"The test server refused the statement: {result.Stderr}");
		}
	}
	#endregion
}
