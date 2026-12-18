using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.Snapshots;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.AddressPoints;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Maps <see cref="AddressPointRow"/> to <c>address_points</c> with the shared key and foreign key of
///              <see cref="SnapshotRowConfiguration{TRow}"/> and a GiST index on the geometry column, which holds EPSG:3857 coordinates as upstream sent them.
/// </summary>
internal sealed class AddressPointConfiguration : SnapshotRowConfiguration<AddressPointRow>
{
	#region Properties
	/// <inheritdoc />
	protected override string TableName => "address_points";
	#endregion

	#region Protected Methods
	/// <inheritdoc />
	protected override void ConfigureColumns(EntityTypeBuilder<AddressPointRow> builder)
	{
		_ = builder.Property(row => row.Text).HasColumnType("text").IsRequired();
		_ = builder.Property(row => row.HouseLetter).HasColumnType("text").IsRequired();
		_ = builder.Property(row => row.Position).HasColumnType("geometry(Point,3857)");
		_ = builder.HasIndex(row => row.Position).HasMethod("gist");
	}
	#endregion
}
