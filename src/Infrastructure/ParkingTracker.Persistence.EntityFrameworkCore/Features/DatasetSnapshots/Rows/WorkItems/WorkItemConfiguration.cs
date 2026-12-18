using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.Snapshots;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.WorkItems;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Maps <see cref="WorkItemRow"/> to <c>works</c> with the shared key and foreign key of
///              <see cref="SnapshotRowConfiguration{TRow}"/> and a GiST index on the geometry column, which holds EPSG:3857 coordinates as upstream sent them.
/// </summary>
internal sealed class WorkItemConfiguration : SnapshotRowConfiguration<WorkItemRow>
{
	#region Properties
	/// <inheritdoc />
	protected override string TableName => "works";
	#endregion

	#region Protected Methods
	/// <inheritdoc />
	protected override void ConfigureColumns(EntityTypeBuilder<WorkItemRow> builder)
	{
		_ = builder.Property(row => row.Kind).HasConversion<string>().HasColumnType("text");
		_ = builder.Property(row => row.Title).HasColumnType("text").IsRequired();
		_ = builder.Property(row => row.Place).HasColumnType("text").IsRequired();
		_ = builder.Property(row => row.ToText).HasColumnType("text");
		_ = builder.Property(row => row.FromText).HasColumnType("text");
		_ = builder.Property(row => row.PerformedBy).HasColumnType("text").IsRequired();
		_ = builder.Property(row => row.Link).HasColumnType("text").IsRequired();
		_ = builder.Property(row => row.StartsAt).HasColumnType("text");
		_ = builder.Property(row => row.EndsAt).HasColumnType("text");
		_ = builder.Property(row => row.Shape).HasColumnType("geometry(Geometry,3857)");
		_ = builder.HasIndex(row => row.Shape).HasMethod("gist");
	}
	#endregion
}
