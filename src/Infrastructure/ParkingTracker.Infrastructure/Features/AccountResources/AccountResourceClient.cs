using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using ParkingTracker.Application.Features.AccountResources.Abstractions;
using ParkingTracker.Application.Features.Accounts.Abstractions;
using ParkingTracker.Contracts.Features.AccountResources;
using ParkingTracker.Infrastructure.Features.Accounts;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Infrastructure.Features.AccountResources;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The HTTP of one account resource that follows the rules of ADR-0043: a strong entity tag that is the revision in quotes, <c>304</c>
///              for a matching <c>If-None-Match</c>, <c>PUT</c> with <c>If-Match</c> or <c>If-None-Match: *</c>, and <c>DELETE</c> with <c>If-Match</c>.
///              A call that fails (no network, a failed token refresh, a time-out, an unreadable body) is a failed result with the account errors; a
///              status the server meant (304, 404, 412, 400, 413, 428) is an outcome that the store decides on. The body of a write is never logged.
/// </summary>
/// <typeparam name="TDocument">The document of the resource.</typeparam>
internal abstract class AccountResourceClient<TDocument> : IRevisionedResourceClient<TDocument>
	where TDocument : class
{
	#region Fields
	/// <summary>
	/// The client of the API.
	/// </summary>
	private readonly HttpClient http;

	/// <summary>
	/// The route of the resource.
	/// </summary>
	private readonly string route;

	/// <summary>
	/// The JSON metadata of the document.
	/// </summary>
	private readonly JsonTypeInfo<TDocument> documentInfo;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="AccountResourceClient{TDocument}"/> class.
	/// </summary>
	/// <param name="http">The client of the API.</param>
	/// <param name="route">The route of the resource, relative to the address of the API.</param>
	/// <param name="documentInfo">The JSON metadata of the document.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	protected AccountResourceClient(HttpClient http, string route, JsonTypeInfo<TDocument> documentInfo)
	{
		ArgumentNullException.ThrowIfNull(http);
		ArgumentException.ThrowIfNullOrWhiteSpace(route);
		ArgumentNullException.ThrowIfNull(documentInfo);
		this.http = http;
		this.route = route;
		this.documentInfo = documentInfo;
	}
	#endregion

	#region IRevisionedResourceClient Implementation
	/// <inheritdoc />
	public async Task<Result<ResourceRead<TDocument>>> GetAsync(long? ifNoneMatchRevision, CancellationToken cancellationToken = default)
	{
		return await ReadAsync(route, ifNoneMatchRevision, documentInfo, cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc />
	public async Task<Result<ResourceWrite>> PutAsync(TDocument document, long? ifMatchRevision, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(document);
		using var request = new HttpRequestMessage(HttpMethod.Put, route) { Content = JsonContent.Create(document, documentInfo) };
		if (ifMatchRevision is { } revision)
		{
			request.Headers.IfMatch.Add(Tag(revision));
		}
		else
		{
			request.Headers.IfNoneMatch.Add(EntityTagHeaderValue.Any);
		}

		return await SendAsync(request, cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc />
	public async Task<Result<ResourceWrite>> DeleteAsync(long ifMatchRevision, CancellationToken cancellationToken = default)
	{
		using var request = new HttpRequestMessage(HttpMethod.Delete, route);
		request.Headers.IfMatch.Add(Tag(ifMatchRevision));
		return await SendAsync(request, cancellationToken).ConfigureAwait(false);
	}
	#endregion

	#region Protected Methods
	/// <summary>
	/// Reads a resource of this client or of a sibling route.
	/// </summary>
	/// <typeparam name="TRead">The document that the route answers.</typeparam>
	/// <param name="path">The route.</param>
	/// <param name="ifNoneMatchRevision">The revision the phone holds, or <see langword="null"/>.</param>
	/// <param name="info">The JSON metadata of the document.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>The answer, or the failure of the call.</returns>
	protected async Task<Result<ResourceRead<TRead>>> ReadAsync<TRead>(string path, long? ifNoneMatchRevision, JsonTypeInfo<TRead> info, CancellationToken cancellationToken)
		where TRead : class
	{
		using var request = new HttpRequestMessage(HttpMethod.Get, path);
		if (ifNoneMatchRevision is { } revision)
		{
			request.Headers.IfNoneMatch.Add(Tag(revision));
		}

		try
		{
			using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
			switch (response.StatusCode)
			{
				case HttpStatusCode.NotModified:
					return ResourceReads.NotModified<TRead>();
				case HttpStatusCode.NotFound:
					return ResourceReads.NotFound<TRead>();
				case HttpStatusCode.Unauthorized:
					return Result.Failure<ResourceRead<TRead>>(AccountErrors.NotSignedIn());
				case HttpStatusCode.OK:
					var document = await response.Content.ReadFromJsonAsync(info, cancellationToken).ConfigureAwait(false);
					var read = ReadRevision(response.Headers.ETag);
					return document is null || read is null
						? Result.Failure<ResourceRead<TRead>>(AccountErrors.Server())
						: ResourceReads.Found(read.Value, document);
				default:
					return Result.Failure<ResourceRead<TRead>>(AccountErrors.Server());
			}
		}
		catch (HttpRequestException exception)
		{
			return Result.Failure<ResourceRead<TRead>>(ErrorOf(exception));
		}
		catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
		{
			// The time limit of the client ran out; a cancel by the caller is not caught.
			return Result.Failure<ResourceRead<TRead>>(AccountErrors.Network());
		}
		catch (JsonException)
		{
			return Result.Failure<ResourceRead<TRead>>(AccountErrors.Server());
		}
	}

	/// <summary>
	/// Sends a write and turns the answer into an outcome.
	/// </summary>
	/// <param name="request">The request, with its precondition.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>The outcome, or the failure of the call.</returns>
	protected async Task<Result<ResourceWrite>> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(request);
		try
		{
			using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
			return await ReadWriteAsync(response, cancellationToken).ConfigureAwait(false);
		}
		catch (HttpRequestException exception)
		{
			return Result.Failure<ResourceWrite>(ErrorOf(exception));
		}
		catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
		{
			return Result.Failure<ResourceWrite>(AccountErrors.Network());
		}
		catch (JsonException)
		{
			return Result.Failure<ResourceWrite>(AccountErrors.Server());
		}
	}

	/// <summary>
	/// Builds the entity tag of a revision: the number in quotes.
	/// </summary>
	/// <param name="revision">The revision.</param>
	/// <returns>The strong entity tag.</returns>
	protected static EntityTagHeaderValue Tag(long revision) => new($"\"{revision.ToString(CultureInfo.InvariantCulture)}\"");
	#endregion

	#region Private Helpers
	/// <summary>
	/// Turns the answer of a write into an outcome.
	/// </summary>
	/// <param name="response">The answer.</param>
	/// <param name="cancellationToken">Cancels the reading of the body.</param>
	/// <returns>The outcome, or the failure when the answer cannot be used.</returns>
	private static async Task<Result<ResourceWrite>> ReadWriteAsync(HttpResponseMessage response, CancellationToken cancellationToken)
	{
		switch (response.StatusCode)
		{
			case HttpStatusCode.OK:
				var revision = await response.Content.ReadFromJsonAsync(AccountResourceJsonContext.Default.ResourceRevisionResponse, cancellationToken).ConfigureAwait(false);
				return revision is null ? Result.Failure<ResourceWrite>(AccountErrors.Server()) : ResourceWrite.Saved(revision.Revision);
			case HttpStatusCode.Created:
				var created = await response.Content.ReadFromJsonAsync(AccountResourceJsonContext.Default.FavouriteCreatedResponse, cancellationToken).ConfigureAwait(false);
				return created is null ? Result.Failure<ResourceWrite>(AccountErrors.Server()) : ResourceWrite.Saved(created.Revision, created.Id);
			case HttpStatusCode.NoContent:
				return ResourceWrite.Saved(0);
			case HttpStatusCode.PreconditionFailed:
				return ResourceWrite.Stale;
			case HttpStatusCode.Conflict:
				return ResourceWrite.Moved;
			case HttpStatusCode.BadRequest:
			case HttpStatusCode.NotFound:
			case HttpStatusCode.RequestEntityTooLarge:
			case HttpStatusCode.PreconditionRequired:
				return ResourceWrite.Rejected((int)response.StatusCode);
			case HttpStatusCode.Unauthorized:
				return Result.Failure<ResourceWrite>(AccountErrors.NotSignedIn());
			default:
				return Result.Failure<ResourceWrite>(AccountErrors.Server());
		}
	}

	/// <summary>
	/// Reads the revision from a strong entity tag.
	/// </summary>
	/// <param name="tag">The entity tag, or <see langword="null"/>.</param>
	/// <returns>The revision, or <see langword="null"/> when the tag is missing or is not a number in quotes.</returns>
	private static long? ReadRevision(EntityTagHeaderValue? tag)
	{
		var text = tag?.Tag.Trim('"');
		return long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var revision) ? revision : null;
	}

	/// <summary>
	/// Names the failure of a call that threw.
	/// </summary>
	/// <param name="exception">What was thrown.</param>
	/// <returns>The refresh error when the token could not be refreshed, otherwise the network error.</returns>
	private static Error ErrorOf(HttpRequestException exception) => exception is TokenRefreshException refresh ? refresh.Error : AccountErrors.Network();
	#endregion
}
