using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.Snapshots;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.ZoneSurfaces;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Maps <see cref="ZoneSurfaceRow"/> to <c>zone_surfaces</c> with the shared key and foreign key of
///              <see cref="SnapshotRowConfiguration{TRow}"/> and a GiST index on the geometry column, which holds EPSG:3857 coordinates as upstream sent them.
/// </summary>
internal sealed class ZoneSurfaceConfiguration : SnapshotRowConfiguration<ZoneSurfaceRow>
{
	#region Properties
	/// <inheritdoc />
	protected override string TableName => "zone_surfaces";
	#endregion

	#region Protected Methods
	/// <inheritdoc />
	protected override void ConfigureColumns(EntityTypeBuilder<ZoneSurfaceRow> builder)
	{
		_ = builder.Property(row => row.ZoneId).HasColumnType("text");
		_ = builder.Property(row => row.FrenchName).HasColumnType("text").IsRequired();
		_ = builder.Property(row => row.DutchName).HasColumnType("text").IsRequired();
		_ = builder.Property(row => row.Municipality).HasColumnType("text").IsRequired();
		_ = builder.Property(row => row.ZoneCode).HasColumnType("text");
		_ = builder.Property(row => row.Shape).HasColumnType("geometry(MultiPolygon,3857)");
		_ = builder.HasIndex(row => row.Shape).HasMethod("gist");
	}
	#endregion
}
