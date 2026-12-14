using ParkingTracker.Contracts.Features.AccountResources;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Application.Features.AccountResources.Abstractions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Port of the parking session on the server: <c>/api/v1/me/parking-session</c> and its timer (ADR-0043).
/// </summary>
public interface IParkingSessionClient : IRevisionedResourceClient<ParkingSessionDocument>
{
	#region Methods
	/// <summary>
	/// Starts or replaces the timer of the session.
	/// </summary>
	/// <param name="timer">The timer.</param>
	/// <param name="ifMatchRevision">The revision of the session.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>A task with the answer, or the failure of the call.</returns>
	Task<Result<ResourceWrite>> PutTimerAsync(TimerDocument timer, long ifMatchRevision, CancellationToken cancellationToken = default);

	/// <summary>
	/// Stops the timer of the session.
	/// </summary>
	/// <param name="ifMatchRevision">The revision of the session.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>A task with the answer, or the failure of the call.</returns>
	Task<Result<ResourceWrite>> DeleteTimerAsync(long ifMatchRevision, CancellationToken cancellationToken = default);
	#endregion
}
