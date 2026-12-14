using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Abstractions;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Errors;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.Shared.Database;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Opens the publication transaction on the connection of the server context (architecture 5.6), so the row copy and the
///              save of the aggregates share it. The statements: a lock timeout of 120 seconds for the transaction, the row foreign keys
///              deferred (they are deferrable since the migration <c>AddRefreshPipelineSupport</c>), a row lock on the area so that two
///              publications of one area run one after the other, and a savepoint before the rows. A lock that times out (SQLSTATE
///              55P03) is the transient failure <c>Refresh.AreaBusy</c>. The context must have no transaction open.
/// </summary>
internal sealed class PublicationTransactions : IPublicationTransactions
{
	#region Constants
	/// <summary>
	/// The name of the savepoint before the rows.
	/// </summary>
	private const string RowsSavepoint = "rows";

	/// <summary>
	/// The SQLSTATE of a lock that timed out.
	/// </summary>
	private const string LockNotAvailable = "55P03";
	#endregion

	#region Static Instances
	/// <summary>
	/// How long to wait for the lock of the area: below the default command timeout of 30 s, so the server gives up before the client does.
	/// </summary>
	internal static readonly TimeSpan DefaultLockTimeout = TimeSpan.FromSeconds(20);
	#endregion

	#region Fields
	/// <summary>
	/// How long to wait for the lock of the area.
	/// </summary>
	private readonly TimeSpan lockTimeout;

	/// <summary>
	/// The server database context.
	/// </summary>
	private readonly ParkingDataDbContext dbContext;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="PublicationTransactions"/> class.
	/// </summary>
	/// <param name="dbContext">The server database context.</param>
	/// <exception cref="ArgumentNullException"><paramref name="dbContext"/> is <see langword="null"/>.</exception>
	public PublicationTransactions(ParkingDataDbContext dbContext)
		: this(dbContext, DefaultLockTimeout)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="PublicationTransactions"/> class with another lock wait, for tests.
	/// </summary>
	/// <param name="dbContext">The server database context.</param>
	/// <param name="lockTimeout">How long to wait for the lock of the area.</param>
	/// <exception cref="ArgumentNullException"><paramref name="dbContext"/> is <see langword="null"/>.</exception>
	internal PublicationTransactions(ParkingDataDbContext dbContext, TimeSpan lockTimeout)
	{
		ArgumentNullException.ThrowIfNull(dbContext);
		this.dbContext = dbContext;
		this.lockTimeout = lockTimeout;
	}
	#endregion

	#region IPublicationTransactions Implementation
	/// <inheritdoc />
	public async Task<Result<IPublicationTransaction>> BeginAsync(AreaCode area, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(area);
		var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
		try
		{
			_ = await dbContext.Database.ExecuteSqlAsync($"SELECT set_config('lock_timeout', {(int)lockTimeout.TotalMilliseconds + "ms"}, true)", cancellationToken).ConfigureAwait(false); // not-user-text: SQL statement, never shown
			_ = await dbContext.Database.ExecuteSqlRawAsync("SET CONSTRAINTS ALL DEFERRED", cancellationToken).ConfigureAwait(false); // not-user-text: SQL statement, never shown
			_ = await dbContext.Database.ExecuteSqlAsync($"SELECT 1 FROM coverage_areas WHERE \"Code\" = {area.Value} FOR UPDATE", cancellationToken).ConfigureAwait(false); // not-user-text: SQL statement, never shown
			await transaction.CreateSavepointAsync(RowsSavepoint, cancellationToken).ConfigureAwait(false);
			return new OpenTransaction(transaction);
		}
		catch (PostgresException exception) when (string.Equals(exception.SqlState, LockNotAvailable, StringComparison.Ordinal))
		{
			await transaction.DisposeAsync().ConfigureAwait(false);
			return Result.Failure<IPublicationTransaction>(PublicationErrors.AreaBusy, ResultExceptionType.Conflict);
		}
		catch (NpgsqlException exception) when (exception.InnerException is TimeoutException)
		{
			// The client gave up before the server: the lock wait counts as a busy area, not as a missing source.
			await transaction.DisposeAsync().ConfigureAwait(false);
			return Result.Failure<IPublicationTransaction>(PublicationErrors.AreaBusy, ResultExceptionType.Conflict);
		}
		catch
		{
			await transaction.DisposeAsync().ConfigureAwait(false);
			throw;
		}
	}
	#endregion

	#region Nested Types
	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : The open publication transaction: it discards the rows back to the savepoint, commits, and rolls back when it is
	///              disposed without a commit.
	/// </summary>
	private sealed class OpenTransaction : IPublicationTransaction
	{
		#region Fields
		/// <summary>
		/// The transaction of the context.
		/// </summary>
		private readonly IDbContextTransaction transaction;
		#endregion

		#region Constructors
		/// <summary>
		/// Initializes a new instance of the <see cref="OpenTransaction"/> class.
		/// </summary>
		/// <param name="transaction">The transaction of the context.</param>
		public OpenTransaction(IDbContextTransaction transaction)
		{
			this.transaction = transaction;
		}
		#endregion

		#region IPublicationTransaction Implementation
		/// <inheritdoc />
		public Task DiscardRowsAsync(CancellationToken cancellationToken)
		{
			return transaction.RollbackToSavepointAsync(RowsSavepoint, cancellationToken);
		}

		/// <inheritdoc />
		public Task CommitAsync(CancellationToken cancellationToken)
		{
			return transaction.CommitAsync(cancellationToken);
		}

		/// <inheritdoc />
		public ValueTask DisposeAsync()
		{
			return transaction.DisposeAsync();
		}
		#endregion
	}
	#endregion
}
