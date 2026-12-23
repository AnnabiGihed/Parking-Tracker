using ParkingTracker.Backend.Application.Features.CityDocuments.Models;
using ParkingTracker.Infrastructure.Upstream.Features.Documents;
using ParkingTracker.Infrastructure.Upstream.Features.Shared.Http;
using ParkingTracker.RefreshJobs.Features.Upstream;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.RefreshJobs.Features.Refresh.CityDocuments;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The City documents of one complete delivery of the admin's phone (ADR-0053), read once from the database, so a run sees
///              one consistent set. It never goes to the City's website: an address outside the delivery is a bad answer.
/// </summary>
public sealed class DeliveredCityDocuments : ICityDocumentReader
{
	#region Fields
	/// <summary>
	/// The documents by address.
	/// </summary>
	private readonly Dictionary<string, CityDocumentUpload> documents;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="DeliveredCityDocuments"/> class.
	/// </summary>
	/// <param name="delivery">The documents of the delivery, at least one.</param>
	/// <exception cref="ArgumentNullException"><paramref name="delivery"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="delivery"/> is empty.</exception>
	public DeliveredCityDocuments(IReadOnlyList<CityDocumentUpload> delivery)
	{
		ArgumentNullException.ThrowIfNull(delivery);
		if (delivery.Count == 0)
		{
			throw new ArgumentException("A delivery holds at least one document.", nameof(delivery)); // not-user-text: diagnostic of the jobs host, never shown
		}

		documents = delivery.ToDictionary(document => document.Url, StringComparer.Ordinal);
		DeliveredAtUtc = delivery.Max(document => document.ReceivedAtUtc);
	}
	#endregion

	#region ICityDocumentReader Implementation
	/// <inheritdoc />
	public DateTimeOffset? DeliveredAtUtc { get; }

	/// <inheritdoc />
	public async Task<Result<UpstreamDocument>> ReadDocumentAsync(SourceCall request, string address, CancellationToken cancellationToken)
	{
		var file = await ReadDocumentFileAsync(request, address, cancellationToken).ConfigureAwait(false);
		return file.IsFailure ? Result.Failure<UpstreamDocument>(file.Error, file.ResultExceptionType) : file.Value.Document;
	}

	/// <inheritdoc />
	public async Task<Result<UpstreamDocumentFile>> ReadDocumentFileAsync(SourceCall request, string address, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(request);
		ArgumentNullException.ThrowIfNull(address);
		if (!documents.TryGetValue(address, out var document))
		{
			return Result.Failure<UpstreamDocumentFile>(SourceFailures.BadResponse(request.Source, request.What));
		}

		using var body = new MemoryStream(document.Content, writable: false);
		var content = await DocumentFingerprint.ReadAsync(body, cancellationToken).ConfigureAwait(false);
		return new UpstreamDocumentFile(document.Content, new UpstreamDocument(content, document.ETag, document.LastModified));
	}
	#endregion
}
