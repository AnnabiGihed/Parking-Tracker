namespace ParkingTracker.Backend.Application.Features.Accounts.Abstractions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : What the API keeps of a validated Google ID token: the subject that identifies the user at Google, the nonce
///              the token is bound to and the client the token was issued to (its audience), which tells a phone sign-in from an
///              admin web sign-in. The subject and the nonce are never logged or stored as is.
/// </summary>
/// <param name="Subject">The Google <c>sub</c> claim.</param>
/// <param name="Nonce">The <c>nonce</c> claim.</param>
/// <param name="Audience">The client identifier the token was issued to: the <c>aud</c> claim, or <c>azp</c> when <c>aud</c> is a list.</param>
public sealed record GoogleIdentity(string Subject, string Nonce, string Audience);
