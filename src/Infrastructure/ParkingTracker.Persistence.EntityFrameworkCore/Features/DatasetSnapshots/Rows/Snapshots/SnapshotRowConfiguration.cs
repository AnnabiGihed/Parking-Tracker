using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ParkingTracker.Domain.Features.DatasetSnapshots.Aggregates;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.Shared.Database;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.Snapshots;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The mapping every snapshot row table shares: the table name, the key of snapshot and position (its index leads with
///              the snapshot, so it also serves the lookup of a snapshot's rows), and a foreign key to <c>dataset_snapshots</c> that
///              cascades, so removing an old snapshot removes its rows. Each table adds its own columns.
/// </summary>
/// <typeparam name="TRow">The row type of the table.</typeparam>
internal abstract class SnapshotRowConfiguration<TRow> : IEntityTypeConfiguration<TRow>
	where TRow : SnapshotRow
{
	#region Properties
	/// <summary>
	/// Gets the name of the table.
	/// </summary>
	protected abstract string TableName { get; }
	#endregion

	#region Configuration
	/// <inheritdoc />
	public void Configure(EntityTypeBuilder<TRow> builder)
	{
		ArgumentNullException.ThrowIfNull(builder);
		builder.ToTable(TableName);
		builder.HasKey(row => new { row.SnapshotId, row.Ordinal });
		builder.Property(row => row.SnapshotId).HasConversion(ParkingDataConverters.SnapshotIdGuid).ValueGeneratedNever();
		builder.Property(row => row.Ordinal).ValueGeneratedNever();
		builder.HasOne<DatasetSnapshot>().WithMany().HasForeignKey(row => row.SnapshotId).IsRequired().OnDelete(DeleteBehavior.Cascade);
		ConfigureColumns(builder);
	}
	#endregion

	#region Protected Methods
	/// <summary>
	/// Configures the columns and indexes of the table beyond the key.
	/// </summary>
	/// <param name="builder">The entity type builder.</param>
	protected abstract void ConfigureColumns(EntityTypeBuilder<TRow> builder);
	#endregion
}
