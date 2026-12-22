using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;
using ParkingTracker.Persistence.EntityFrameworkCore;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.Shared.Database;
using ParkingTracker.RefreshJobs.Features.Hosting;
using ParkingTracker.Testing.PostgreSql;
using Pivot.Framework.Application.Abstractions;

namespace ParkingTracker.RefreshJobs.Tests;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Runs the real jobs host against a throw-away database laid out like the server: migrated by the owner role, then
///              under the policy of <c>roles.sql</c> and <c>grants.sql</c>, so the host runs with the rights of the role
///              <c>pt_jobs</c> it has in production. It builds the host with <see cref="RefreshJobsHostExtensions.AddRefreshJobs"/>,
///              starts and stops it, and gives the tests the owner connection to write what another process would write and the
///              superuser connection to read what the host left in the database. Only one host may run at a time (the collection
///              of the tests guarantees it); <see cref="DisposeAsync"/> stops the host.
/// </summary>
internal sealed class JobsHostHarness : IAsyncDisposable
{
	#region Constants
	/// <summary>
	/// The name the Hangfire server announces in the tests.
	/// </summary>
	public const string ServerName = "jobs-test";

	/// <summary>
	/// The time a host gets to stop.
	/// </summary>
	private static readonly TimeSpan StopTimeout = TimeSpan.FromSeconds(20);
	#endregion

	#region Fields
	/// <summary>
	/// Adds the registrations a test needs on top of the host.
	/// </summary>
	private readonly Action<IServiceCollection>? configure;

	/// <summary>
	/// The connection string the host is given.
	/// </summary>
	private readonly string hostConnectionString;

	/// <summary>
	/// The host that runs, or <see langword="null"/> when none does.
	/// </summary>
	private IHost? host;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="JobsHostHarness"/> class.
	/// </summary>
	/// <param name="database">The prepared database.</param>
	/// <param name="hostConnectionString">The connection string the host is given.</param>
	/// <param name="configure">Adds the registrations a test needs on top of the host.</param>
	private JobsHostHarness(TestDatabase database, string hostConnectionString, Action<IServiceCollection>? configure)
	{
		Database = database;
		this.hostConnectionString = hostConnectionString;
		this.configure = configure;
	}
	#endregion

	#region Properties
	/// <summary>
	/// Gets the database of the test.
	/// </summary>
	public TestDatabase Database { get; }

	/// <summary>
	/// Gets the host that runs.
	/// </summary>
	/// <exception cref="InvalidOperationException">No host runs.</exception>
	public IHost Host => host ?? throw new InvalidOperationException("The host is not started.");
	#endregion

	#region Factory Methods
	/// <summary>
	/// Prepares a database laid out like the server and migrated, under the server policy, without starting the host.
	/// </summary>
	/// <param name="server">The shared server.</param>
	/// <param name="configure">Adds the registrations a test needs on top of the host.</param>
	/// <param name="connectionOf">Chooses the connection string the host is given from the database, or <see langword="null"/> for the one of the jobs role.</param>
	/// <returns>The harness.</returns>
	public static async Task<JobsHostHarness> PrepareAsync(PostgisServer server, Action<IServiceCollection>? configure = null, Func<TestDatabase, string>? connectionOf = null)
	{
		ArgumentNullException.ThrowIfNull(server);
		var database = await server.CreateDatabaseWithRolesAsync().ConfigureAwait(false);
		var options = new DbContextOptionsBuilder<ParkingDataDbContext>()
			.UseNpgsql(database.OwnerConnectionString, npgsql => npgsql.UseNetTopologySuite())
			.Options;
		using (var context = new ParkingDataDbContext(options))
		{
			await context.Database.MigrateAsync().ConfigureAwait(false);
		}

		var roles = await File.ReadAllTextAsync("roles.sql").ConfigureAwait(false);
		var grants = await File.ReadAllTextAsync("grants.sql").ConfigureAwait(false);
		await server.ApplyServerPolicyAsync(database, roles, grants).ConfigureAwait(false);
		return new JobsHostHarness(database, connectionOf?.Invoke(database) ?? database.JobsConnectionString, configure);
	}
	#endregion

	#region Public Methods
	/// <summary>
	/// Builds a new host with the production composition and starts it.
	/// </summary>
	/// <returns>A task that completes when the host has started.</returns>
	public async Task StartAsync()
	{
		var builder = Microsoft.Extensions.Hosting.Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { EnvironmentName = Environments.Development });
		_ = builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>(StringComparer.Ordinal)
		{
			["ConnectionStrings:ParkingData"] = hostConnectionString,
			["RefreshJobs:ServerName"] = ServerName,
			["RefreshJobs:Outbox:PollingInterval"] = "00:00:01",
			["RefreshJobs:Rdw:QueueFirstRun"] = "false",
		});
		_ = builder.Logging.ClearProviders();
		_ = builder.AddRefreshJobs();
		configure?.Invoke(builder.Services);
		var built = builder.Build();
		try
		{
			await built.StartAsync().ConfigureAwait(false);
		}
		catch
		{
			// A host that failed to start has nothing to stop; dispose it so the failure reaches the test unchanged.
			built.Dispose();
			throw;
		}

		host = built;
	}

	/// <summary>
	/// Stops and disposes the host that runs; does nothing when none does.
	/// </summary>
	/// <returns>A task that completes when the host has stopped.</returns>
	public async Task StopAsync()
	{
		var running = host;
		host = null;
		if (running is null)
		{
			return;
		}

		using var timeout = new CancellationTokenSource(StopTimeout);
		try
		{
			await running.StopAsync(timeout.Token).ConfigureAwait(false);
		}
		finally
		{
			running.Dispose();
		}
	}

	/// <summary>
	/// Builds a container with the ports of the persistence layer on the owner connection, as another process would write.
	/// </summary>
	/// <returns>The container; the caller disposes it.</returns>
	public ServiceProvider CreateOwnerServices()
	{
		var services = new ServiceCollection();
		_ = services.AddLogging();
		_ = services.AddScoped<ICurrentUserProvider, OwnerUser>();
		_ = services.AddParkingDataPersistence(Database.OwnerConnectionString);
		return services.BuildServiceProvider();
	}

	/// <summary>
	/// Runs a statement as the superuser and returns its first value.
	/// </summary>
	/// <param name="sql">The statement.</param>
	/// <returns>The first value, or <see langword="null"/>.</returns>
	public async Task<object?> ScalarAsync(string sql)
	{
		using var connection = new NpgsqlConnection(Database.AdminConnectionString);
		await connection.OpenAsync().ConfigureAwait(false);
		using var command = new NpgsqlCommand(sql, connection);
		var value = await command.ExecuteScalarAsync().ConfigureAwait(false);
		return value is DBNull ? null : value;
	}

	/// <summary>
	/// Runs a statement as the superuser.
	/// </summary>
	/// <param name="sql">The statement.</param>
	/// <returns>A task that completes when the statement has run.</returns>
	public async Task ExecuteAsync(string sql)
	{
		using var connection = new NpgsqlConnection(Database.AdminConnectionString);
		await connection.OpenAsync().ConfigureAwait(false);
		using var command = new NpgsqlCommand(sql, connection);
		_ = await command.ExecuteNonQueryAsync().ConfigureAwait(false);
	}

	/// <summary>
	/// Polls a condition every 250 milliseconds until it holds.
	/// </summary>
	/// <param name="condition">The condition.</param>
	/// <param name="timeout">How long to wait.</param>
	/// <returns><see langword="true"/> when the condition held within the time.</returns>
	public static async Task<bool> WaitUntilAsync(Func<Task<bool>> condition, TimeSpan timeout)
	{
		ArgumentNullException.ThrowIfNull(condition);
		var deadline = DateTime.UtcNow + timeout;
		while (DateTime.UtcNow < deadline)
		{
			if (await condition().ConfigureAwait(false))
			{
				return true;
			}

			await Task.Delay(TimeSpan.FromMilliseconds(250)).ConfigureAwait(false);
		}

		return await condition().ConfigureAwait(false);
	}
	#endregion

	#region IAsyncDisposable Implementation
	/// <inheritdoc />
	public async ValueTask DisposeAsync()
	{
		await StopAsync().ConfigureAwait(false);
	}
	#endregion

	#region Nested Types
	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : The actor of the audit stamps the tests write as another process.
	/// </summary>
	private sealed class OwnerUser : ICurrentUserProvider
	{
		#region Public Methods
		/// <inheritdoc />
		public string GetCurrentUser() => "test-owner";
		#endregion
	}
	#endregion
}
