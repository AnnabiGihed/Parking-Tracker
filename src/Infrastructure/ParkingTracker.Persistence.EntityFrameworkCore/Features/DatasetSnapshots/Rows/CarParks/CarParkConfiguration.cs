using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.Snapshots;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.CarParks;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Maps <see cref="CarParkRow"/> to <c>car_parks</c> with the shared key and foreign key of
///              <see cref="SnapshotRowConfiguration{TRow}"/> and a GiST index on the geometry column, which holds EPSG:3857 coordinates as upstream sent them.
/// </summary>
internal sealed class CarParkConfiguration : SnapshotRowConfiguration<CarParkRow>
{
	#region Properties
	/// <inheritdoc />
	protected override string TableName => "car_parks";
	#endregion

	#region Protected Methods
	/// <inheritdoc />
	protected override void ConfigureColumns(EntityTypeBuilder<CarParkRow> builder)
	{
		_ = builder.Property(row => row.Name).HasColumnType("text");
		_ = builder.Property(row => row.Address).HasColumnType("text").IsRequired();
		_ = builder.Property(row => row.Capacity).HasColumnType("text");
		_ = builder.Property(row => row.DisabledCapacity).HasColumnType("text");
		_ = builder.Property(row => row.Operator).HasColumnType("text");
		_ = builder.Property(row => row.Phone).HasColumnType("text");
		_ = builder.Property(row => row.MaxHeight).HasColumnType("text");
		_ = builder.Property(row => row.Position).HasColumnType("geometry(Point,3857)");
		_ = builder.HasIndex(row => row.Position).HasMethod("gist");
	}
	#endregion
}
