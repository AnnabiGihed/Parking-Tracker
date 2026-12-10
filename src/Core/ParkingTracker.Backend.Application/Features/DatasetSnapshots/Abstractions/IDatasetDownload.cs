using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Models;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.DatasetSnapshots.Aggregates;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Features.DatasetSnapshots.Abstractions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Port to the download of one source for a refresh run. The publication handler hands it the row stager, and it
///              streams the upstream pages into the snapshot rows one page at a time, so a dataset is never held as a whole. When the
///              download stops early, <see cref="Failure"/> says why and the rows already written are discarded by the caller.
/// </summary>
public interface IDatasetDownload
{
	#region Properties
	/// <summary>
	/// Gets the source the download fetches.
	/// </summary>
	SourceKind Source { get; }

	/// <summary>
	/// Gets the number of upstream requests sent so far.
	/// </summary>
	int Requests { get; }

	/// <summary>
	/// Gets the number of response bytes read so far.
	/// </summary>
	long Bytes { get; }

	/// <summary>
	/// Gets why the download stopped early, or <see langword="null"/> when it did not.
	/// </summary>
	Error? Failure { get; }
	#endregion

	#region Methods
	/// <summary>
	/// Downloads the source and writes its rows with the stager.
	/// </summary>
	/// <param name="stager">Writes the rows of the snapshot.</param>
	/// <param name="snapshotId">The snapshot the rows belong to.</param>
	/// <param name="cancellationToken">Cancels the download.</param>
	/// <returns>A task with the rows written and their hash; after a failure the rows written before it.</returns>
	Task<StagedRows> StageAsync(ISnapshotRowStager stager, DatasetSnapshotId snapshotId, CancellationToken cancellationToken);
	#endregion
}
