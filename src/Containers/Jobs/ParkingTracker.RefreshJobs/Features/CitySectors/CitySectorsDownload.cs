using System.Runtime.CompilerServices;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Abstractions;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Models;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.DatasetSnapshots.Aggregates;
using ParkingTracker.Domain.Features.Sectors.ValueObjects;
using ParkingTracker.Domain.Features.Sectors.ValueObjects.SectorParts;
using ParkingTracker.Infrastructure.Upstream.Features.Shared.Http;
using ParkingTracker.RefreshJobs.Features.Refresh.CityDocuments;
using ParkingTracker.RefreshJobs.Features.Upstream;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.RefreshJobs.Features.CitySectors;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The download of the City sectors (ADR-0043 step 11), which replaces the former Python builder (<c>build_city_sectors.py</c>, deleted): it reads the official
///              document of each published sector, one at a time, and gives the stager the sector rebuilt from it. A sector whose document
///              has the SHA-256 the published sector already holds is passed on untouched, so an unchanged City never changes the dataset
///              and a misreading of the parser cannot reach a sector whose document did not change. A changed document is read as text
///              (<see cref="CityPdfText"/>), parsed (<see cref="CityStreetTable"/>) and checked against the street count of the published
///              sector with the guard of the publication (a drop of more than 20 % is refused, as are an unreadable document and a
///              document with no street). The name, the municipality, the area and the tolerance agreements of a sector are never read from
///              a document, so they stay as published. A document that cannot be read, that the service refuses, that is not a PDF or that
///              fails the check sets <see cref="Failure"/> and ends the stream, so the caller discards the rows already written and the
///              published sectors stay.
/// </summary>
public sealed class CitySectorsDownload : ICityDocumentDownload
{
	#region Constants
	/// <summary>
	/// The name of the data in failure messages, the one the phone uses.
	/// </summary>
	private const string What = "bruxelles.be";
	#endregion

	#region Fields
	/// <summary>
	/// The published sectors, in publication order, which the new sectors replace one by one.
	/// </summary>
	private readonly IReadOnlyList<SectorDefinition> published;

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

	#region Properties
	/// <inheritdoc />
	public DateTimeOffset? DeliveredAtUtc => reader.DeliveredAtUtc;

	/// <inheritdoc />
	public SourceKind Source => SourceKind.CitySectors;

	/// <inheritdoc />
	public int Requests => requests;

	/// <inheritdoc />
	public long Bytes => bytes;

	/// <inheritdoc />
	public Error? Failure { get; private set; }
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="CitySectorsDownload"/> class.
	/// </summary>
	/// <param name="published">The published sectors, in publication order.</param>
	/// <param name="reader">Reads one document.</param>
	/// <param name="timeout">The limit of time of the download of one document.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public CitySectorsDownload(IReadOnlyList<SectorDefinition> published, ICityDocumentReader reader, TimeSpan timeout)
	{
		ArgumentNullException.ThrowIfNull(published);
		ArgumentNullException.ThrowIfNull(reader);
		this.published = published;
		this.reader = reader;
		call = new SourceCall(UpstreamService.City, What, timeout);
	}
	#endregion

	#region IDatasetDownload Implementation
	/// <inheritdoc />
	public Task<StagedRows> StageAsync(ISnapshotRowStager stager, DatasetSnapshotId snapshotId, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(stager);
		ArgumentNullException.ThrowIfNull(snapshotId);
		return stager.StageCitySectorsAsync(snapshotId, ReadSectorsAsync(cancellationToken), cancellationToken);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Streams the sectors, one document at a time.
	/// </summary>
	/// <param name="cancellationToken">Cancels the download.</param>
	/// <returns>The sectors; the stream ends early when <see cref="Failure"/> is set.</returns>
	private async IAsyncEnumerable<SectorDefinition> ReadSectorsAsync([EnumeratorCancellation] CancellationToken cancellationToken)
	{
		foreach (var sector in published)
		{
			if (sector.Sources.Count == 0)
			{
				yield return sector;
				continue;
			}

			var rebuilt = await RebuildAsync(sector, cancellationToken).ConfigureAwait(false);
			if (rebuilt is null)
			{
				yield break;
			}

			yield return rebuilt;
		}
	}

	/// <summary>
	/// Reads the document of a sector and rebuilds the sector from it when the document changed.
	/// </summary>
	/// <param name="sector">The published sector.</param>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns>The sector to publish, or <see langword="null"/> when <see cref="Failure"/> was set.</returns>
	private async Task<SectorDefinition?> RebuildAsync(SectorDefinition sector, CancellationToken cancellationToken)
	{
		var url = sector.Sources[0].Url;
		_ = Interlocked.Increment(ref requests);
		var read = await reader.ReadDocumentFileAsync(call, url, cancellationToken).ConfigureAwait(false);
		if (read.IsFailure)
		{
			Failure = read.Error;
			return null;
		}

		var file = read.Value;
		_ = Interlocked.Add(ref bytes, file.Bytes.Length);
		if (!file.Document.Content.IsPdf)
		{
			Failure = SourceFailures.BadResponse(UpstreamService.City, What);
			return null;
		}

		if (string.Equals(file.Document.Content.Sha256, sector.Sources[0].Sha256, StringComparison.Ordinal))
		{
			return sector;
		}

		return Rebuild(sector, url, file);
	}

	/// <summary>
	/// Rebuilds a sector from a document that changed, and checks the result against the published sector.
	/// </summary>
	/// <param name="sector">The published sector.</param>
	/// <param name="url">The address of the document.</param>
	/// <param name="file">The document.</param>
	/// <returns>The new sector, or <see langword="null"/> when the document cannot be read or fails the check and <see cref="Failure"/> was set.</returns>
	private SectorDefinition? Rebuild(SectorDefinition sector, string url, UpstreamDocumentFile file)
	{
		IReadOnlyList<SectorStreet> streets;
		try
		{
			streets = CityStreetTable.Parse(CityPdfText.Read(file.Bytes));
		}
		catch (InvalidDataException)
		{
			Failure = RefreshFailures.CitySectorUnreadable;
			return null;
		}

		if (PublicationGuard.Default.Check(sector.Streets.Count, streets.Count).IsFailure)
		{
			Failure = RefreshFailures.CitySectorStreetsDropped;
			return null;
		}

		var fingerprint = new SourceFingerprint(url, file.Document.ETag, file.Document.Content.Length, file.Document.LastModified, file.Document.Content.Sha256);

		// Only the document that changed is replaced: any other source of the sector is kept as published.
		return sector with { Sources = [fingerprint, .. sector.Sources.Skip(1)], Streets = streets };
	}
	#endregion
}
