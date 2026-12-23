namespace ParkingTracker.Backend.Application.Features.Accounts.Abstractions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : Port to the nonces the API issued for sign-ins, kept as their SHA-256 hash only. The hash is in the database, so a
///              restart during a sign-in loses none, and it is consumed with one atomic statement, so two requests cannot both use it. Both operations
///              take effect at once, not with a unit of work: a consumed nonce stays consumed whatever happens afterwards.
/// </summary>
public interface ISignInChallengeStore
{
	#region Methods
	/// <summary>
	/// Stores the hash of a new nonce and removes the nonces that expired before <paramref name="now"/>.
	/// </summary>
	/// <param name="nonceHash">The hash of the nonce, 64 uppercase hexadecimal characters.</param>
	/// <param name="expiresAt">The instant after which the nonce is refused.</param>
	/// <param name="now">The current moment, the limit of the purge.</param>
	/// <param name="cancellationToken">Cancels the write.</param>
	/// <returns>A task that completes when the nonce is stored.</returns>
	Task CreateAsync(string nonceHash, DateTimeOffset expiresAt, DateTimeOffset now, CancellationToken cancellationToken = default);

	/// <summary>
	/// Consumes a nonce: deletes it when it exists and has not expired at <paramref name="now"/>.
	/// </summary>
	/// <param name="nonceHash">The hash of the nonce, 64 uppercase hexadecimal characters.</param>
	/// <param name="now">The current moment.</param>
	/// <param name="cancellationToken">Cancels the write.</param>
	/// <returns>A task with <see langword="true"/> when this call consumed the nonce; <see langword="false"/> when it is unknown, used or expired.</returns>
	Task<bool> ConsumeAsync(string nonceHash, DateTimeOffset now, CancellationToken cancellationToken = default);
	#endregion
}
