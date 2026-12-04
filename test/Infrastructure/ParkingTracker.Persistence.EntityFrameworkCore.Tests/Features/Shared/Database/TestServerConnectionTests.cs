using System.Globalization;
using Npgsql;
using ParkingTracker.Testing.PostgreSql;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Tests.Features.Shared.Database;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Tests for the connection strings of the shared test server: a connection returned to the pool of a test database
///              is closed on the server soon after, so the idle pools of finished tests cannot add up past the server's
///              default 100 connections.
/// </summary>
[Collection(PostgisServerGroup.Name)]
public sealed class TestServerConnectionTests
{
	#region Fields
	/// <summary>
	/// How long the test waits for the pool to close an idle connection; well above the idle lifetime of the test strings.
	/// </summary>
	private static readonly TimeSpan CloseTimeout = TimeSpan.FromSeconds(20);

	/// <summary>
	/// The shared server.
	/// </summary>
	private readonly PostgisServer server;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="TestServerConnectionTests"/> class.
	/// </summary>
	/// <param name="server">The shared server.</param>
	public TestServerConnectionTests(PostgisServer server)
	{
		this.server = server;
	}
	#endregion

	#region Connection Tests
	/// <summary>
	/// Verifies that the pooled connections a test opened to its database are closed on the server once they are idle.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task PooledConnections_OnceIdle_ShouldBeClosedOnTheServer()
	{
		var database = await server.CreateDatabaseWithRolesAsync();
		await OpenAndReturnAsync(database.OwnerConnectionString, count: 3);
		(await ConnectionsToAsync(database)).Should().BeGreaterThan(0);

		var closed = await WaitUntilAsync(async () => await ConnectionsToAsync(database).ConfigureAwait(false) == 0, CloseTimeout);

		closed.Should().BeTrue("idle pooled connections to a finished test database must not stay open");
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Opens several connections at once and returns them all to the pool.
	/// </summary>
	/// <param name="connectionString">The connection string of the pool.</param>
	/// <param name="count">How many connections to open together.</param>
	/// <returns>A task that completes when every connection is back in the pool.</returns>
	private static async Task OpenAndReturnAsync(string connectionString, int count)
	{
		var connections = new List<NpgsqlConnection>();
		try
		{
			for (var index = 0; index < count; index++)
			{
				var connection = new NpgsqlConnection(connectionString);
				connections.Add(connection);
				await connection.OpenAsync().ConfigureAwait(false);
			}
		}
		finally
		{
			foreach (var connection in connections)
			{
				await connection.DisposeAsync().ConfigureAwait(false);
			}
		}
	}

	/// <summary>
	/// Counts the server connections to the test database, as seen from a connection to another database.
	/// </summary>
	/// <param name="database">The test database.</param>
	/// <returns>The number of connections.</returns>
	private static async Task<long> ConnectionsToAsync(TestDatabase database)
	{
		var builder = new NpgsqlConnectionStringBuilder(database.AdminConnectionString) { Database = "postgres", Pooling = false };
		var connection = new NpgsqlConnection(builder.ConnectionString);
		await using (connection.ConfigureAwait(false))
		{
			await connection.OpenAsync().ConfigureAwait(false);
			var command = new NpgsqlCommand("SELECT count(*) FROM pg_stat_activity WHERE datname = @name", connection);
			await using (command.ConfigureAwait(false))
			{
				_ = command.Parameters.AddWithValue("name", database.Name);
				return Convert.ToInt64(await command.ExecuteScalarAsync().ConfigureAwait(false), CultureInfo.InvariantCulture);
			}
		}
	}

	/// <summary>
	/// Checks a condition every half second until it holds or the time is up.
	/// </summary>
	/// <param name="condition">The condition.</param>
	/// <param name="timeout">How long to wait.</param>
	/// <returns><see langword="true"/> when the condition held in time.</returns>
	private static async Task<bool> WaitUntilAsync(Func<Task<bool>> condition, TimeSpan timeout)
	{
		var deadline = DateTime.UtcNow + timeout;
		while (DateTime.UtcNow < deadline)
		{
			if (await condition().ConfigureAwait(false))
			{
				return true;
			}

			await Task.Delay(TimeSpan.FromMilliseconds(500)).ConfigureAwait(false);
		}

		return await condition().ConfigureAwait(false);
	}
	#endregion
}
