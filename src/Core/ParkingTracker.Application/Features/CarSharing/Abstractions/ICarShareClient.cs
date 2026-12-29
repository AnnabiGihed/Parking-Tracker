using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Application.Features.CarSharing.Abstractions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Port to the shared car of the account on the server (ADR-0058).
/// </summary>
public interface ICarShareClient
{
	#region Methods
	/// <summary>
	/// Asks whether the shared car may stand where it is parked.
	/// </summary>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>A task with the answer, or a failure when there is none now.</returns>
	Task<Result<CarAnswer>> GetAnswerAsync(CancellationToken cancellationToken = default);

	/// <summary>
	/// Reads the side the account is on. A server without sharing answers as one where nothing is shared.
	/// </summary>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>A task with the status, or a failure from <see cref="CarShareFailures"/> or the account failures.</returns>
	Task<Result<CarShareStatus>> GetAsync(CancellationToken cancellationToken = default);

	/// <summary>
	/// Asks for a code another person can join with; an older code stops working.
	/// </summary>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>A task with the code, or a failure.</returns>
	Task<Result<CarShareCode>> CreateCodeAsync(CancellationToken cancellationToken = default);

	/// <summary>
	/// Joins the car of the person who gave a code.
	/// </summary>
	/// <param name="code">The code.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>A task with the new status, or a failure.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="code"/> is <see langword="null"/>.</exception>
	Task<Result<CarShareStatus>> JoinAsync(string code, CancellationToken cancellationToken = default);

	/// <summary>
	/// Stops sharing, on either side; without a share it does nothing.
	/// </summary>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>A task with the outcome.</returns>
	Task<Result> StopAsync(CancellationToken cancellationToken = default);
	#endregion
}
