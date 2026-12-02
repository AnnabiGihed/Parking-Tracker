using Microsoft.EntityFrameworkCore;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Abstractions;
using ParkingTracker.Domain.Features.DatasetSnapshots.Aggregates;
using Pivot.Framework.Infrastructure.Persistence.EntityFrameworkCore.Repositories;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Features.DatasetSnapshots;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The repository of the dataset snapshots on PostgreSQL. It reads and stages only the header of a snapshot; its rows are
///              written apart, by bulk copy, and read through no-tracking queries.
/// </summary>
internal sealed class DatasetSnapshotRepository : BaseAsyncCommandRepository<DatasetSnapshot, DatasetSnapshotId>, IDatasetSnapshotRepository
{
	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="DatasetSnapshotRepository"/> class.
	/// </summary>
	/// <param name="dbContext">The server database context.</param>
	public DatasetSnapshotRepository(DbContext dbContext)
		: base(dbContext)
	{
	}
	#endregion
}
