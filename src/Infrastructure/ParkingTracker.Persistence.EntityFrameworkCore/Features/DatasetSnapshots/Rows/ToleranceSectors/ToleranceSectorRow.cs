using ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.Sectors;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots.Rows.ToleranceSectors;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : One row of <c>reference_tolerance_sectors</c>: a sector that carries tolerance agreements with a neighbouring
///              municipality (see <see cref="SectorRow"/>).
/// </summary>
public sealed class ToleranceSectorRow : SectorRow;
