using ParkingTracker.Backend.Application.Features.Accounts.Abstractions;
using Pivot.Framework.Authentication.Google.Mobile;
using Pivot.Framework.Domain.Shared;
using GoogleIdentity = ParkingTracker.Backend.Application.Features.Accounts.Abstractions.GoogleIdentity;

namespace ParkingTracker.ApiService.Features.Authentication.GoogleSignIn;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Verifies Google sign-ins with Pivot's <see cref="GoogleMobileSignIn"/> (ADR-0051), for the phone and for the admin web app,
///              which exchange their ID token at the same endpoint. The identity carries the audience of the token, which decides
///              later whether the sign-in can start an admin session.
/// </summary>
internal sealed class PivotGoogleSignInVerifier : IGoogleSignInVerifier
{
	#region Fields
	/// <summary>
	/// Pivot's exchange.
	/// </summary>
	private readonly GoogleMobileSignIn exchange;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="PivotGoogleSignInVerifier"/> class.
	/// </summary>
	/// <param name="exchange">Pivot's exchange.</param>
	/// <exception cref="ArgumentNullException"><paramref name="exchange"/> is <see langword="null"/>.</exception>
	public PivotGoogleSignInVerifier(GoogleMobileSignIn exchange)
	{
		ArgumentNullException.ThrowIfNull(exchange);
		this.exchange = exchange;
	}
	#endregion

	#region IGoogleSignInVerifier Implementation
	/// <inheritdoc />
	public async Task<Result<IssuedSignInChallenge>> CreateChallengeAsync(CancellationToken cancellationToken = default)
	{
		var challenge = await exchange.CreateChallengeAsync(cancellationToken).ConfigureAwait(false);
		return challenge.Map(issued => new IssuedSignInChallenge(issued.Nonce, issued.ExpiresAt));
	}

	/// <inheritdoc />
	public async Task<Result<GoogleIdentity>> VerifyAsync(string idToken, CancellationToken cancellationToken = default)
	{
		var identity = await exchange.ExchangeAsync(idToken, cancellationToken).ConfigureAwait(false);

		// Pivot always names the audience of an exchanged token; an empty one would match no admin client.
		return identity.Map(verified => new GoogleIdentity(verified.Subject, verified.Audience ?? string.Empty));
	}
	#endregion
}
