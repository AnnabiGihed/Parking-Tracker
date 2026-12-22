using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.Snapshots;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.VehicleModels;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Maps <see cref="VehicleModelRow"/> to <c>reference_vehicle_models</c> with the shared key and foreign key of
///              <see cref="SnapshotRowConfiguration{TRow}"/>, and an index on the snapshot and the make code, which the read of one
///              make's models uses.
/// </summary>
internal sealed class VehicleModelConfiguration : SnapshotRowConfiguration<VehicleModelRow>
{
	#region Properties
	/// <inheritdoc />
	protected override string TableName => "reference_vehicle_models";
	#endregion

	#region Protected Methods
	/// <inheritdoc />
	protected override void ConfigureColumns(EntityTypeBuilder<VehicleModelRow> builder)
	{
		_ = builder.Property(row => row.MakeCode).HasColumnType("text").IsRequired();
		_ = builder.Property(row => row.Name).HasColumnType("text").IsRequired();
		_ = builder.Property(row => row.FirstYear).HasColumnType("integer");
		_ = builder.Property(row => row.LastYear).HasColumnType("integer");
		_ = builder.Property(row => row.Registrations).HasColumnType("integer");
		_ = builder.HasIndex(row => new { row.SnapshotId, row.MakeCode });
	}
	#endregion
}
