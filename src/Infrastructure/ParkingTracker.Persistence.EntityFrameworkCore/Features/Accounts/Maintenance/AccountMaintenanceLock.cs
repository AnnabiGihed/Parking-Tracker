using Microsoft.EntityFrameworkCore;
using Npgsql;
using ParkingTracker.Backend.Application.Features.AccountResources.Abstractions;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.Shared.Database;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Features.Accounts.Maintenance;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The lock of the account maintenance pass on PostgreSQL (ADR-0043): a session-level advisory lock on the connection
///              of the context,  which stays open for the pass (the caller keeps the scope of the context alive until it disposes
///              the holder). <c>pg_try_advisory_lock</c> does not wait, so an instance that finds the lock taken skips the  pass;
///              the lock is released when the holder is disposed, and the server drops it if the connection is lost.
/// </summary>
internal sealed class AccountMaintenanceLock : IAccountMaintenanceLock
{
	#region Fields
	/// <summary>
	/// The server database context, which names the connection string.
	/// </summary>
	private readonly ParkingDataDbContext dbContext;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="AccountMaintenanceLock"/> class.
	/// </summary>
	/// <param name="dbContext">The server database context.</param>
	public AccountMaintenanceLock(ParkingDataDbContext dbContext)
	{
		ArgumentNullException.ThrowIfNull(dbContext);
		this.dbContext = dbContext;
	}
	#endregion

	#region IAccountMaintenanceLock Implementation
	/// <inheritdoc />
	public async Task<IAsyncDisposable?> TryAcquireAsync(CancellationToken cancellationToken)
	{
		await dbContext.Database.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
		var taken = false;
		try
		{
			var connection = (NpgsqlConnection)dbContext.Database.GetDbConnection();
			var command = new NpgsqlCommand("SELECT pg_try_advisory_lock(@key)", connection); // not-user-text: SQL statement, never shown
			await using (command.ConfigureAwait(false))
			{
				command.Parameters.AddWithValue("key", IAccountMaintenanceLock.LockKey);
				taken = (bool)(await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false))!;
			}
		}
		finally
		{
			if (!taken)
			{
				await dbContext.Database.CloseConnectionAsync().ConfigureAwait(false);
			}
		}

		return taken ? new Holder(dbContext) : null;
	}
	#endregion

	#region Nested Types
	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : Holds the connection of the context that owns the advisory lock, and unlocks it before the
	///              connection goes back to the pool.
	/// </summary>
	private sealed class Holder : IAsyncDisposable
	{
		#region Fields
		/// <summary>
		/// The context whose connection owns the lock.
		/// </summary>
		private readonly ParkingDataDbContext dbContext;
		#endregion

		#region Constructors
		/// <summary>
		/// Initializes a new instance of the <see cref="Holder"/> class.
		/// </summary>
		/// <param name="dbContext">The context whose open connection owns the lock.</param>
		public Holder(ParkingDataDbContext dbContext)
		{
			this.dbContext = dbContext;
		}
		#endregion

		#region IAsyncDisposable Implementation
		/// <inheritdoc />
		public async ValueTask DisposeAsync()
		{
			try
			{
				var connection = (NpgsqlConnection)dbContext.Database.GetDbConnection();
				var command = new NpgsqlCommand("SELECT pg_advisory_unlock(@key)", connection); // not-user-text: SQL statement, never shown
				await using (command.ConfigureAwait(false))
				{
					command.Parameters.AddWithValue("key", IAccountMaintenanceLock.LockKey);
					_ = await command.ExecuteScalarAsync().ConfigureAwait(false);
				}
			}
			finally
			{
				// Closing the connection resets the session, which drops the lock even when the unlock failed.
				await dbContext.Database.CloseConnectionAsync().ConfigureAwait(false);
			}
		}
		#endregion
	}
	#endregion
}
