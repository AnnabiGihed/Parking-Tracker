using Microsoft.EntityFrameworkCore;
using Pivot.Framework.Infrastructure.Abstraction.Outbox.Models;
using Pivot.Framework.Infrastructure.Persistence.EntityFrameworkCore.Configuration;
using Pivot.Framework.Infrastructure.Persistence.EntityFrameworkCore.PersistenceContext;
using Pivot.Framework.Infrastructure.Persistence.PostgreSQL.Configuration;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Features.Shared.Database;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The write-side database context of the server (ADR-0010). It declares the PostGIS extension and applies the entity
///              configurations of the assembly (the accounts with their sessions and encrypted profiles, the sign-in challenges and the erasure log, and the
///              parking data: coverage areas, refresh runs, dataset snapshots and the snapshot row tables), and the outbox and inbox tables of Pivot. The extension itself is created by the migration, which
///              runs as the owner role; the API runs with a role that cannot create extensions.
/// </summary>
public sealed class ParkingDataDbContext : PivotDbContextBase
{
	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="ParkingDataDbContext"/> class with the options the host or the design-time factory built.
	/// </summary>
	/// <param name="options">The context options.</param>
	public ParkingDataDbContext(DbContextOptions<ParkingDataDbContext> options)
		: base(options)
	{
	}
	#endregion

	#region Protected Methods
	/// <inheritdoc />
	protected override void OnModelCreating(ModelBuilder modelBuilder)
	{
		base.OnModelCreating(modelBuilder);
		_ = modelBuilder.HasPostgresExtension("postgis");

		// The outbox the unit of work writes and the inbox of the idempotent admin commands. Only the outbox override of Pivot's
		// PostgreSQL package is applied: ApplyPostgreSqlConfigurations would also add the event history table, which is not used.
		_ = modelBuilder.Entity<OutboxMessage>().ToTable("OutboxMessages");
		_ = modelBuilder.ApplyConfiguration(new OutboxMessageConsumerConfiguration());
		_ = modelBuilder.ApplyConfiguration(new PostgreSqlOutboxMessageConfiguration());
		_ = modelBuilder.ApplyConfigurationsFromAssembly(typeof(ParkingDataDbContext).Assembly);

		// The auditable aggregates enter the model through the configurations above, after the base call looked for them.
		_ = modelBuilder.ApplyDomainPrimitives();
	}
	#endregion
}
