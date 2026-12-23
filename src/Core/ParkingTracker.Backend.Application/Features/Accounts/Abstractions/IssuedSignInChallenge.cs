namespace ParkingTracker.Backend.Application.Features.Accounts.Abstractions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : A sign-in challenge the API issued: the nonce the client hands to Google, with the instant it expires.
/// </summary>
/// <param name="Nonce">The random single-use nonce; only its hash is stored.</param>
/// <param name="ExpiresAt">The instant after which the nonce is refused.</param>
public sealed record IssuedSignInChallenge(string Nonce, DateTimeOffset ExpiresAt);
