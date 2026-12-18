using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.Snapshots;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.SectorMailles;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Maps <see cref="SectorMailleRow"/> to <c>sector_mailles</c> with the shared key and foreign key of
///              <see cref="SnapshotRowConfiguration{TRow}"/> and a GiST index on the geometry column, which holds EPSG:3857 coordinates as upstream sent them.
/// </summary>
internal sealed class SectorMailleConfiguration : SnapshotRowConfiguration<SectorMailleRow>
{
	#region Properties
	/// <inheritdoc />
	protected override string TableName => "sector_mailles";
	#endregion

	#region Protected Methods
	/// <inheritdoc />
	protected override void ConfigureColumns(EntityTypeBuilder<SectorMailleRow> builder)
	{
		_ = builder.Property(row => row.ZoneCode).HasColumnType("text").IsRequired();
		_ = builder.Property(row => row.NameFrench).HasColumnType("text");
		_ = builder.Property(row => row.Shape).HasColumnType("geometry(MultiPolygon,3857)");
		_ = builder.HasIndex(row => row.Shape).HasMethod("gist");
	}
	#endregion
}
