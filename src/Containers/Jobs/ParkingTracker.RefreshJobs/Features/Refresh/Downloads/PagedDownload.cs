using System.Runtime.CompilerServices;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Abstractions;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Models;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.DatasetSnapshots.Aggregates;
using ParkingTracker.Infrastructure.Upstream.Features.Shared.Parsing;
using ParkingTracker.RefreshJobs.Features.Upstream;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.RefreshJobs.Features.Refresh.Downloads;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The download of one source from one or more paged layers (architecture 5.6). It reads the layers in order and pages
///              each one, one request at a time, until a page has fewer features than its size (the raw count, because the parsers
///              drop features without a geometry) or the page limit is reached. Rows are streamed to the stager as they are parsed, and
///              the body of a page lives only inside <c>ReadPageAsync</c>, so one page is in memory at a time. A failure sets
///              <see cref="Failure"/> and ends the stream; the caller then discards the rows already written. A source whose rows
///              must be checked as a whole (the municipality outlines) passes a check; its rows are then also kept until the end.
/// </summary>
/// <typeparam name="TRow">The type of the rows the source gives.</typeparam>
public sealed class PagedDownload<TRow> : IDatasetDownload
{
	#region Fields
	/// <summary>
	/// The layers, read in order.
	/// </summary>
	private readonly IReadOnlyList<PagedLayer<TRow>> layers;

	/// <summary>
	/// Reads one page.
	/// </summary>
	private readonly UpstreamPageReader reader;

	/// <summary>
	/// The most pages read from one layer.
	/// </summary>
	private readonly int maxPages;

	/// <summary>
	/// Writes the rows with the stager.
	/// </summary>
	private readonly Func<ISnapshotRowStager, DatasetSnapshotId, IAsyncEnumerable<TRow>, CancellationToken, Task<StagedRows>> stage;

	/// <summary>
	/// Checks every row of the download once the last page is read, or <see langword="null"/> when the rows need no such check.
	/// </summary>
	private readonly Func<IReadOnlyCollection<TRow>, Result>? checkAll;

	/// <summary>
	/// The number of requests sent.
	/// </summary>
	private int requests;

	/// <summary>
	/// The number of bytes read.
	/// </summary>
	private long bytes;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="PagedDownload{TRow}"/> class.
	/// </summary>
	/// <param name="source">The source of the download.</param>
	/// <param name="layers">The layers, read in order.</param>
	/// <param name="reader">Reads one page.</param>
	/// <param name="maxPages">The most pages read from one layer.</param>
	/// <param name="stage">Writes the rows with the stager.</param>
	/// <param name="checkAll">Checks every row of the download once the last page is read; a failure becomes <see cref="Failure"/>.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public PagedDownload(
		SourceKind source,
		IReadOnlyList<PagedLayer<TRow>> layers,
		UpstreamPageReader reader,
		int maxPages,
		Func<ISnapshotRowStager, DatasetSnapshotId, IAsyncEnumerable<TRow>, CancellationToken, Task<StagedRows>> stage,
		Func<IReadOnlyCollection<TRow>, Result>? checkAll = null)
	{
		ArgumentNullException.ThrowIfNull(layers);
		ArgumentNullException.ThrowIfNull(reader);
		ArgumentNullException.ThrowIfNull(stage);
		Source = source;
		this.layers = layers;
		this.reader = reader;
		this.maxPages = maxPages;
		this.stage = stage;
		this.checkAll = checkAll;
	}
	#endregion

	#region Properties
	/// <inheritdoc />
	public SourceKind Source { get; }

	/// <inheritdoc />
	public int Requests => requests;

	/// <inheritdoc />
	public long Bytes => bytes;

	/// <inheritdoc />
	public Error? Failure { get; private set; }
	#endregion

	#region IDatasetDownload Implementation
	/// <inheritdoc />
	public Task<StagedRows> StageAsync(ISnapshotRowStager stager, DatasetSnapshotId snapshotId, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(stager);
		ArgumentNullException.ThrowIfNull(snapshotId);
		return stage(stager, snapshotId, ReadRowsAsync(cancellationToken), cancellationToken);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Streams the rows of every layer, page by page.
	/// </summary>
	/// <param name="cancellationToken">Cancels the download.</param>
	/// <returns>The rows; the stream ends early when <see cref="Failure"/> is set.</returns>
	private async IAsyncEnumerable<TRow> ReadRowsAsync([EnumeratorCancellation] CancellationToken cancellationToken)
	{
		var kept = checkAll is null ? null : new List<TRow>();
		foreach (var layer in layers)
		{
			var start = 0;
			for (var page = 0; page <= maxPages; page++)
			{
				var read = await ReadPageAsync(layer, start, cancellationToken).ConfigureAwait(false);
				if (read.IsFailure)
				{
					Failure = read.Error;
					yield break;
				}

				// Only an empty page ends the layer: a service may cap a page below the size asked for, and a short page is then not the last.
				if (read.Value.RawCount == 0)
				{
					break;
				}

				if (page == maxPages)
				{
					Failure = RefreshFailures.PageLimit;
					yield break;
				}

				foreach (var row in read.Value.Rows)
				{
					kept?.Add(row);
					yield return row;
				}

				start += read.Value.RawCount;
			}
		}

		var checkedAll = kept is null ? Result.Success() : checkAll!(kept);
		if (checkedAll.IsFailure)
		{
			Failure = checkedAll.Error;
		}
	}

	/// <summary>
	/// Requests one page and parses it; the body is not kept after this method returns.
	/// </summary>
	/// <param name="layer">The layer.</param>
	/// <param name="start">The start index of the page.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>The rows of the page and the number of features it held, or the failure.</returns>
	private async Task<Result<PageRows>> ReadPageAsync(PagedLayer<TRow> layer, int start, CancellationToken cancellationToken)
	{
		_ = Interlocked.Increment(ref requests);
		var page = await reader.ReadAsync(layer.Call, layer.Address(start, layer.PageSize), cancellationToken).ConfigureAwait(false);
		if (page.IsFailure)
		{
			return Result.Failure<PageRows>(page.Error, page.ResultExceptionType);
		}

		_ = Interlocked.Add(ref bytes, page.Value.Bytes);
		var raw = GeoJson.ReadFeatures(page.Value.Body, layer.Call.Source, layer.Call.What, FeatureFilter.All, features => features.Count);
		if (raw.IsFailure)
		{
			return Result.Failure<PageRows>(raw.Error, raw.ResultExceptionType);
		}

		var parsed = layer.Parse(page.Value.Body);
		return parsed.IsFailure
			? Result.Failure<PageRows>(parsed.Error, parsed.ResultExceptionType)
			: new PageRows(parsed.Value, raw.Value);
	}
	#endregion

	#region Nested Types
	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : The rows of one page and the number of features the page held before the parser dropped any.
	/// </summary>
	/// <param name="Rows">The parsed rows.</param>
	/// <param name="RawCount">The number of features of the page.</param>
	private readonly record struct PageRows(IReadOnlyList<TRow> Rows, int RawCount);
	#endregion
}
