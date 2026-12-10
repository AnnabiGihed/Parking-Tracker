using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.DatasetSnapshots.Aggregates;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.Shared.Database;
using ParkingTracker.Testing.PostgreSql;
using Pivot.Framework.Application.Abstractions;
using Pivot.Framework.Infrastructure.Persistence.EntityFrameworkCore.Outbox.Publisher;
using Pivot.Framework.Infrastructure.Persistence.EntityFrameworkCore.Outbox.Repositories;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Tests.Features.Shared.Database;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : What the parking data tests share: a migrated database on the shared server, a context on it built the way the
///              design-time factory builds one, a staged snapshot to point datasets and fetches at, and a clock that stands still.
/// </summary>
internal static class ParkingDataTestSupport
{
	#region Static Instances
	/// <summary>
	/// The moment the tests start at.
	/// </summary>
	public static readonly DateTimeOffset Start = new(2026, 12, 2, 9, 0, 0, TimeSpan.Zero);
	#endregion

	#region Constants
	/// <summary>
	/// The actor the test host names for the audit.
	/// </summary>
	public const string Actor = "test-actor";
	#endregion

	#region Public Methods
	/// <summary>
	/// Builds the unit of work the way the registrations do, with the outbox writer and a fixed actor.
	/// </summary>
	/// <param name="context">The context to save.</param>
	/// <returns>The unit of work.</returns>
	internal static ParkingDataUnitOfWork CreateUnitOfWork(ParkingDataDbContext context)
	{
		var publisher = new DomainEventPublisher<ParkingDataDbContext>(new OutboxRepository<ParkingDataDbContext>(context), NullLogger<DomainEventPublisher<ParkingDataDbContext>>.Instance);
		return new ParkingDataUnitOfWork(context, new FixedUser(), publisher, NullLogger<ParkingDataUnitOfWork>.Instance);
	}

	/// <summary>
	/// Makes a database on the server and migrates it as the superuser.
	/// </summary>
	/// <param name="server">The shared server.</param>
	/// <returns>The connection string of the migrated database.</returns>
	public static async Task<string> CreateMigratedDatabaseAsync(PostgisServer server)
	{
		ArgumentNullException.ThrowIfNull(server);
		var database = await server.CreateEmptyDatabaseAsync().ConfigureAwait(false);
		using var context = CreateContext(database.AdminConnectionString);
		await context.Database.MigrateAsync().ConfigureAwait(false);
		return database.AdminConnectionString;
	}

	/// <summary>
	/// Builds the context the way the design-time factory does, on the given connection string.
	/// </summary>
	/// <param name="connectionString">The connection string.</param>
	/// <returns>The context.</returns>
	public static ParkingDataDbContext CreateContext(string connectionString)
	{
		var options = new DbContextOptionsBuilder<ParkingDataDbContext>()
			.UseNpgsql(connectionString, npgsql => npgsql.UseNetTopologySuite())
			.Options;
		return new ParkingDataDbContext(options);
	}

	/// <summary>
	/// Stages and saves a snapshot of a source of the City of Brussels.
	/// </summary>
	/// <param name="connectionString">The connection string.</param>
	/// <param name="source">The source of the snapshot.</param>
	/// <param name="seed">A number that makes the content hash differ from another snapshot's.</param>
	/// <param name="area">The area of the snapshot, or <see langword="null"/> for the City of Brussels.</param>
	/// <returns>The saved snapshot.</returns>
	public static async Task<DatasetSnapshot> SaveStagedSnapshotAsync(string connectionString, SourceKind source, byte seed, AreaCode? area = null)
	{
		var snapshot = DatasetSnapshot.Stage(area ?? AreaCode.Create("bruxelles").Value, source, HashOf(seed), 100, Start).Value;
		using var context = CreateContext(connectionString);
		await new DatasetSnapshotRepository(context).AddAsync(snapshot).ConfigureAwait(false);
		await context.SaveChangesAsync().ConfigureAwait(false);
		return snapshot;
	}

	/// <summary>
	/// Computes the content hash of one byte, a stand-in for the canonical rows of a snapshot.
	/// </summary>
	/// <param name="seed">The byte.</param>
	/// <returns>The content hash.</returns>
	public static ContentHash HashOf(byte seed) => ContentHash.Compute([seed]);
	#endregion

	#region Nested Types
	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : An actor provider that always names the same actor, as a host would.
	/// </summary>
	public sealed class FixedUser : ICurrentUserProvider
	{
		#region Public Methods
		/// <inheritdoc />
		public string GetCurrentUser() => Actor;
		#endregion
	}

	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : A clock that returns one moment until it is moved.
	/// </summary>
	public sealed class StillClock : TimeProvider
	{
		#region Fields
		/// <summary>
		/// The current moment of the clock.
		/// </summary>
		private DateTimeOffset now = Start;
		#endregion

		#region Public Methods
		/// <summary>
		/// Moves the clock forward.
		/// </summary>
		/// <param name="by">How far to move it.</param>
		public void Advance(TimeSpan by) => now += by;

		/// <inheritdoc />
		public override DateTimeOffset GetUtcNow() => now;
		#endregion
	}
	#endregion
}
