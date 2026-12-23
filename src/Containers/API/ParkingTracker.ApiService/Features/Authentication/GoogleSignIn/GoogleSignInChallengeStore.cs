using ParkingTracker.Backend.Application.Features.Accounts.Abstractions;
using Pivot.Framework.Authentication.Google.Mobile;

namespace ParkingTracker.ApiService.Features.Authentication.GoogleSignIn;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Gives Pivot's Google sign-in the challenge table of this database (ADR-0051), so a challenge survives a restart of the
///              API. The persistence project stays free of Pivot's web package, which the hosts without sign-in do not need.
/// </summary>
internal sealed class GoogleSignInChallengeStore : IGoogleSignInChallengeStore
{
	#region Fields
	/// <summary>
	/// The table of the challenges.
	/// </summary>
	private readonly ISignInChallengeStore challenges;

	/// <summary>
	/// The clock that decides which rows a new challenge purges.
	/// </summary>
	private readonly TimeProvider clock;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="GoogleSignInChallengeStore"/> class.
	/// </summary>
	/// <param name="challenges">The table of the challenges.</param>
	/// <param name="clock">The clock that decides which rows a new challenge purges.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public GoogleSignInChallengeStore(ISignInChallengeStore challenges, TimeProvider clock)
	{
		ArgumentNullException.ThrowIfNull(challenges);
		ArgumentNullException.ThrowIfNull(clock);
		this.challenges = challenges;
		this.clock = clock;
	}
	#endregion

	#region IGoogleSignInChallengeStore Implementation
	/// <inheritdoc />
	public async ValueTask<bool> TryStoreAsync(string nonceHash, DateTimeOffset expiresAt, CancellationToken cancellationToken)
	{
		// The hash is the primary key: a second reservation of the same hash throws instead of replacing the first.
		await challenges.CreateAsync(nonceHash, expiresAt, clock.GetUtcNow(), cancellationToken).ConfigureAwait(false);
		return true;
	}

	/// <inheritdoc />
	public async ValueTask<bool> TryConsumeAsync(string nonceHash, DateTimeOffset now, CancellationToken cancellationToken)
	{
		return await challenges.ConsumeAsync(nonceHash, now, cancellationToken).ConfigureAwait(false);
	}
	#endregion
}
