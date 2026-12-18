using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.Snapshots;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.ChargingPoints;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Maps <see cref="ChargingPointRow"/> to <c>charging_points</c> with the shared key and foreign key of
///              <see cref="SnapshotRowConfiguration{TRow}"/> and a GiST index on the geometry column, which holds EPSG:3857 coordinates as upstream sent them.
/// </summary>
internal sealed class ChargingPointConfiguration : SnapshotRowConfiguration<ChargingPointRow>
{
	#region Properties
	/// <inheritdoc />
	protected override string TableName => "charging_points";
	#endregion

	#region Protected Methods
	/// <inheritdoc />
	protected override void ConfigureColumns(EntityTypeBuilder<ChargingPointRow> builder)
	{
		_ = builder.Property(row => row.Operator).HasColumnType("text");
		_ = builder.Property(row => row.Points).HasColumnType("text");
		_ = builder.Property(row => row.Power).HasColumnType("text");
		_ = builder.Property(row => row.Standard).HasColumnType("text");
		_ = builder.Property(row => row.Type).HasColumnType("text");
		_ = builder.Property(row => row.Position).HasColumnType("geometry(Point,3857)");
		_ = builder.HasIndex(row => row.Position).HasMethod("gist");
	}
	#endregion
}
