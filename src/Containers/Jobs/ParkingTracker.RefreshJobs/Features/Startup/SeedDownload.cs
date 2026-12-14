using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Abstractions;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Models;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.DatasetSnapshots.Aggregates;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.RefreshJobs.Features.Startup;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : A download whose rows are already in memory, which is how a seed enters the publication pipeline (ADR-0043): the rows
///              of a seed file go through the same stager, the same guard and the same publication transaction as the rows of an
///              upstream source. It makes no request, moves no bytes and cannot fail half way.
/// </summary>
/// <typeparam name="TRow">The type of the rows.</typeparam>
public sealed class SeedDownload<TRow> : IDatasetDownload
{
	#region Fields
	/// <summary>
	/// The rows of the seed, in the order to keep.
	/// </summary>
	private readonly IReadOnlyList<TRow> rows;

	/// <summary>
	/// Writes the rows with the right method of the stager.
	/// </summary>
	private readonly Func<ISnapshotRowStager, DatasetSnapshotId, IAsyncEnumerable<TRow>, CancellationToken, Task<StagedRows>> stage;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="SeedDownload{TRow}"/> class.
	/// </summary>
	/// <param name="source">The source the rows belong to.</param>
	/// <param name="rows">The rows of the seed, in the order to keep.</param>
	/// <param name="stage">Writes the rows with the right method of the stager.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public SeedDownload(SourceKind source, IReadOnlyList<TRow> rows, Func<ISnapshotRowStager, DatasetSnapshotId, IAsyncEnumerable<TRow>, CancellationToken, Task<StagedRows>> stage)
	{
		ArgumentNullException.ThrowIfNull(rows);
		ArgumentNullException.ThrowIfNull(stage);
		Source = source;
		this.rows = rows;
		this.stage = stage;
	}
	#endregion

	#region Properties
	/// <inheritdoc />
	public SourceKind Source { get; }

	/// <inheritdoc />
	public int Requests => 0;

	/// <inheritdoc />
	public long Bytes => 0;

	/// <inheritdoc />
	public Error? Failure => null;
	#endregion

	#region Public Methods
	/// <inheritdoc />
	public Task<StagedRows> StageAsync(ISnapshotRowStager stager, DatasetSnapshotId snapshotId, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(stager);
		return stage(stager, snapshotId, rows.ToAsyncEnumerable(), cancellationToken);
	}
	#endregion
}
