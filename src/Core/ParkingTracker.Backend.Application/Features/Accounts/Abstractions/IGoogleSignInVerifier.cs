using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Features.Accounts.Abstractions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Port to the check of a Google sign-in (ADR-0051): it issues the one-time challenge a sign-in is bound to, and verifies the
///              ID token that comes back together with its challenge. Both belong to one port, because a token is only proof of a
///              sign-in once its challenge is consumed.
/// </summary>
public interface IGoogleSignInVerifier
{
	#region Methods
	/// <summary>
	/// Issues and stores a new challenge.
	/// </summary>
	/// <param name="cancellationToken">Cancels the write.</param>
	/// <returns>A task with the challenge, or a failure when it could not be reserved.</returns>
	Task<Result<IssuedSignInChallenge>> CreateChallengeAsync(CancellationToken cancellationToken = default);

	/// <summary>
	/// Verifies an ID token (signature against Google's published keys, issuer, audience, expiry) and then consumes the challenge in
	/// it at once, outside any unit of work: it stays consumed whatever happens afterwards. A token that fails its check leaves the
	/// challenge usable.
	/// </summary>
	/// <param name="idToken">The ID token as the app sent it.</param>
	/// <param name="cancellationToken">Cancels the check.</param>
	/// <returns>A task with the Google identity, or an authentication failure that does not say which check failed; the log of the adapter does.</returns>
	Task<Result<GoogleIdentity>> VerifyAsync(string idToken, CancellationToken cancellationToken = default);
	#endregion
}
