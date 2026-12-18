using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.Snapshots;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.AreaOutlines;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Maps <see cref="AreaOutlineRow"/> to <c>area_outlines</c> with the shared key and foreign key of
///              <see cref="SnapshotRowConfiguration{TRow}"/> and a GiST index on the geometry column, which holds EPSG:3857 coordinates as upstream sent them.
/// </summary>
internal sealed class AreaOutlineConfiguration : SnapshotRowConfiguration<AreaOutlineRow>
{
	#region Properties
	/// <inheritdoc />
	protected override string TableName => "area_outlines";
	#endregion

	#region Protected Methods
	/// <inheritdoc />
	protected override void ConfigureColumns(EntityTypeBuilder<AreaOutlineRow> builder)
	{
		_ = builder.Property(row => row.AreaCode).HasColumnType("text").IsRequired();
		_ = builder.Property(row => row.NationalCode).HasColumnType("text").IsRequired();
		_ = builder.Property(row => row.FrenchName).HasColumnType("text").IsRequired();
		_ = builder.Property(row => row.DutchName).HasColumnType("text").IsRequired();
		_ = builder.Property(row => row.Shape).HasColumnType("geometry(MultiPolygon,3857)");
		_ = builder.HasIndex(row => row.Shape).HasMethod("gist");
	}
	#endregion
}
