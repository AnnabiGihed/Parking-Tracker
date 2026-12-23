using System.Runtime.CompilerServices;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Abstractions;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Models;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.DatasetSnapshots.Aggregates;
using ParkingTracker.Domain.Features.Sectors.ValueObjects;
using ParkingTracker.Infrastructure.Upstream.Features.Shared.Http;
using ParkingTracker.RefreshJobs.Features.Upstream;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.RefreshJobs.Features.Refresh.CityDocuments;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The download of the City documents (architecture 5.6): it reads each official document in order and gives its
///              fingerprint (address, <c>ETag</c>, size, <c>Last-Modified</c>, SHA-256) to the stager as soon as the document is read.
///              A document that cannot be read, that the service refuses or that is not a PDF (a page of the website in its place)
///              sets <see cref="Failure"/> and ends the stream, so the caller discards the rows already written and the previous
///              dataset stays published.
/// </summary>
public sealed class CityDocumentsDownload : ICityDocumentDownload
{
	#region Constants
	/// <summary>
	/// The name of the data in failure messages, the one the phone uses.
	/// </summary>
	private const string What = "bruxelles.be";
	#endregion

	#region Fields
	/// <summary>
	/// The addresses of the documents, read in order.
	/// </summary>
	private readonly IReadOnlyList<string> urls;

	/// <summary>
	/// Reads one document.
	/// </summary>
	private readonly ICityDocumentReader reader;

	/// <summary>
	/// The service, the name of the data and the limit of time of a document.
	/// </summary>
	private readonly SourceCall call;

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
	/// Initializes a new instance of the <see cref="CityDocumentsDownload"/> class.
	/// </summary>
	/// <param name="urls">The addresses of the documents, read in order.</param>
	/// <param name="reader">Reads one document.</param>
	/// <param name="timeout">The limit of time of the download of one document.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public CityDocumentsDownload(IReadOnlyList<string> urls, ICityDocumentReader reader, TimeSpan timeout)
	{
		ArgumentNullException.ThrowIfNull(urls);
		ArgumentNullException.ThrowIfNull(reader);
		this.urls = urls;
		this.reader = reader;
		call = new SourceCall(UpstreamService.City, What, timeout);
	}
	#endregion

	#region Properties
	/// <inheritdoc />
	public DateTimeOffset? DeliveredAtUtc => reader.DeliveredAtUtc;

	/// <inheritdoc />
	public SourceKind Source => SourceKind.CityDocuments;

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
		return stager.StageOfficialDocumentsAsync(snapshotId, ReadFingerprintsAsync(cancellationToken), cancellationToken);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Streams the fingerprint of every document, one document at a time.
	/// </summary>
	/// <param name="cancellationToken">Cancels the download.</param>
	/// <returns>The fingerprints; the stream ends early when <see cref="Failure"/> is set.</returns>
	private async IAsyncEnumerable<SourceFingerprint> ReadFingerprintsAsync([EnumeratorCancellation] CancellationToken cancellationToken)
	{
		foreach (var url in urls)
		{
			_ = Interlocked.Increment(ref requests);
			var read = await reader.ReadDocumentAsync(call, url, cancellationToken).ConfigureAwait(false);
			if (read.IsFailure)
			{
				Failure = read.Error;
				yield break;
			}

			var document = read.Value;
			_ = Interlocked.Add(ref bytes, document.Content.Length);
			if (!document.Content.IsPdf)
			{
				Failure = SourceFailures.BadResponse(UpstreamService.City, What);
				yield break;
			}

			yield return new SourceFingerprint(url, document.ETag, document.Content.Length, document.LastModified, document.Content.Sha256);
		}
	}
	#endregion
}
