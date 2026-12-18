using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.Snapshots;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.VehicleMakes;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Maps <see cref="VehicleMakeRow"/> to <c>reference_vehicle_makes</c> with the shared key and foreign key of
///              <see cref="SnapshotRowConfiguration{TRow}"/>.
/// </summary>
internal sealed class VehicleMakeConfiguration : SnapshotRowConfiguration<VehicleMakeRow>
{
	#region Properties
	/// <inheritdoc />
	protected override string TableName => "reference_vehicle_makes";
	#endregion

	#region Protected Methods
	/// <inheritdoc />
	protected override void ConfigureColumns(EntityTypeBuilder<VehicleMakeRow> builder)
	{
		_ = builder.Property(row => row.MakeCode).HasColumnType("text").IsRequired();
		_ = builder.Property(row => row.Name).HasColumnType("text").IsRequired();
		_ = builder.Property(row => row.Aliases).HasColumnType("jsonb").IsRequired();
	}
	#endregion
}
