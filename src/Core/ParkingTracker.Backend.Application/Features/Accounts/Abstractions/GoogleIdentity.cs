namespace ParkingTracker.Backend.Application.Features.Accounts.Abstractions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : What the API keeps of a verified Google ID token: the subject that identifies the user at Google and the client
///              the token was issued to (its audience), which tells a phone sign-in from an admin web sign-in. The subject is never
///              logged or stored as is.
/// </summary>
/// <param name="Subject">The Google <c>sub</c> claim.</param>
/// <param name="Audience">The client identifier the token was issued to: the <c>aud</c> claim.</param>
public sealed record GoogleIdentity(string Subject, string Audience);
