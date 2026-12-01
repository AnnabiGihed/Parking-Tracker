using ParkingTracker.Application.Features.Sectors.Abstractions;
using ParkingTracker.Infrastructure.Features.Shared.Http;
using ParkingTracker.Infrastructure.Upstream.Features.Shared.Http;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Infrastructure.Features.Sectors;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : Reads the official documents of the City of Brussels over HTTP. It only fetches: the headers (HEAD), or the
///              document with its SHA-256. Headers are a hint; deciding whether the document changed is the job of the
///              official-list checker.
/// </summary>
internal sealed class CityDocumentsClient : ICityDocumentsClient
{
	#region Constants
	/// <summary>
	/// The name of the source, for the failure messages.
	/// </summary>
	private const string What = "bruxelles.be";
	#endregion

	#region Fields
	/// <summary>
	/// HTTP client the source requests go through.
	/// </summary>
	private readonly HttpClient client;

	/// <summary>
	/// Time limits applied to each request.
	/// </summary>
	private readonly SourceTimeouts timeouts;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="CityDocumentsClient"/> class.
	/// </summary>
	/// <param name="client">The HTTP client of the service.</param>
	/// <param name="timeouts">The limits of time.</param>
	public CityDocumentsClient(HttpClient client, SourceTimeouts timeouts)
	{
		this.client = client;
		this.timeouts = timeouts;
	}
	#endregion

	#region ICityDocumentsClient Implementation
	/// <inheritdoc />
	public Task<Result<DocumentHeaders>> GetHeadersAsync(string url, CancellationToken cancellationToken)
	{
		return DocumentHttp.HeadAsync(client, new SourceCall(UpstreamService.City, What, timeouts.Request), url, cancellationToken);
	}

	/// <inheritdoc />
	public Task<Result<DownloadedDocument>> DownloadAsync(string url, CancellationToken cancellationToken)
	{
		return DocumentHttp.DownloadAsync(client, new SourceCall(UpstreamService.City, What, timeouts.Download), url, cancellationToken);
	}
	#endregion
}
