using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Application.Features.AccountResources.Abstractions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The routes that the card, the parking session and the vehicle share (ADR-0043): <c>GET</c> with the entity tag, <c>PUT</c> with
///              <c>If-Match</c> or <c>If-None-Match: *</c>, and <c>DELETE</c> with <c>If-Match</c>. A failure of the call (no network, a failed refresh,
///              a server error) is a failed <see cref="Result{TValue}"/>; a status the server meant (304, 404, 412, 409, 400) is an outcome.
/// </summary>
/// <typeparam name="TDocument">The document of the resource.</typeparam>
public interface IRevisionedResourceClient<TDocument>
	where TDocument : class
{
	#region Methods
	/// <summary>
	/// Reads the resource.
	/// </summary>
	/// <param name="ifNoneMatchRevision">The revision the phone holds, sent as <c>If-None-Match</c>, or <see langword="null"/>.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>A task with the answer, or the failure of the call.</returns>
	Task<Result<ResourceRead<TDocument>>> GetAsync(long? ifNoneMatchRevision, CancellationToken cancellationToken = default);

	/// <summary>
	/// Creates or replaces the resource.
	/// </summary>
	/// <param name="document">The document.</param>
	/// <param name="ifMatchRevision">The revision to replace, or <see langword="null"/> to create it with <c>If-None-Match: *</c>.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>A task with the answer, or the failure of the call.</returns>
	Task<Result<ResourceWrite>> PutAsync(TDocument document, long? ifMatchRevision, CancellationToken cancellationToken = default);

	/// <summary>
	/// Deletes the resource.
	/// </summary>
	/// <param name="ifMatchRevision">The revision to delete.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>A task with the answer, or the failure of the call.</returns>
	Task<Result<ResourceWrite>> DeleteAsync(long ifMatchRevision, CancellationToken cancellationToken = default);
	#endregion
}
