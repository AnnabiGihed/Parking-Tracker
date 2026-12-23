using ParkingTracker.Infrastructure.Upstream.Features.Shared.Http;
using ParkingTracker.RefreshJobs.Features.Upstream;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.RefreshJobs.Features.Refresh.CityDocuments;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Reads the official documents of the City of Brussels for the downloads: from the City's website, or from the delivery
///              of the admin's phone (ADR-0053).
/// </summary>
public interface ICityDocumentReader
{
	#region Properties
	/// <summary>
	/// Gets when the newest document of the delivery was received, or <see langword="null"/> when the documents come from the City's website.
	/// </summary>
	DateTimeOffset? DeliveredAtUtc { get; }
	#endregion

	#region Methods
	/// <summary>
	/// Reads one document and fingerprints it.
	/// </summary>
	/// <param name="request">The service, the name of the data and the limit of time.</param>
	/// <param name="address">The address of the document.</param>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns>The fingerprint with the headers, or the failure.</returns>
	Task<Result<UpstreamDocument>> ReadDocumentAsync(SourceCall request, string address, CancellationToken cancellationToken);

	/// <summary>
	/// Reads one document and keeps its bytes next to its fingerprint.
	/// </summary>
	/// <param name="request">The service, the name of the data and the limit of time.</param>
	/// <param name="address">The address of the document.</param>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns>The bytes with the fingerprint, or the failure.</returns>
	Task<Result<UpstreamDocumentFile>> ReadDocumentFileAsync(SourceCall request, string address, CancellationToken cancellationToken);
	#endregion
}
