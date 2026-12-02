using ParkingTracker.Domain.Features.DatasetSnapshots.Aggregates;
using Pivot.Framework.Domain.Repositories;

namespace ParkingTracker.Backend.Application.Features.DatasetSnapshots.Abstractions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Port to the dataset snapshots of the server, the headers of the staged rows. Changes are staged and applied when the
///              unit of work saves; the rows themselves are written apart from this port, by bulk copy.
/// </summary>
public interface IDatasetSnapshotRepository : IAsyncCommandRepository<DatasetSnapshot, DatasetSnapshotId>
{
}
