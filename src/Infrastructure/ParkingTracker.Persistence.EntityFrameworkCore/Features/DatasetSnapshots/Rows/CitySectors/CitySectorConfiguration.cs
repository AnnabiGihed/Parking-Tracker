using ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.Sectors;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.CitySectors;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Maps <see cref="CitySectorRow"/> to <c>reference_city_sectors</c>.
/// </summary>
internal sealed class CitySectorConfiguration : SectorRowConfiguration<CitySectorRow>
{
	#region Properties
	/// <inheritdoc />
	protected override string TableName => "reference_city_sectors";
	#endregion
}
