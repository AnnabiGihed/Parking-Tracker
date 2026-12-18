using ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.Sectors;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.ToleranceSectors;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Maps <see cref="ToleranceSectorRow"/> to <c>reference_tolerance_sectors</c>.
/// </summary>
internal sealed class ToleranceSectorConfiguration : SectorRowConfiguration<ToleranceSectorRow>
{
	#region Properties
	/// <inheritdoc />
	protected override string TableName => "reference_tolerance_sectors";
	#endregion
}
