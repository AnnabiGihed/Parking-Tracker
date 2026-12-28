namespace ParkingTracker.Contracts.Features.CarSharing;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : What the account has to do with a shared car (ADR-0058). It holds nothing about the other person.
/// </summary>
/// <param name="Role">One of <see cref="CarShareRoles"/>.</param>
/// <param name="JoinedOn">The day the second person joined, for the owner and the member.</param>
/// <param name="CodeExpiresAt">Until when an open code of the account's car works, or <see langword="null"/>.</param>
/// <param name="ShareKey">An opaque value of the share, for the owner and the member; <see langword="null"/> without one. Another share has another
/// value; nothing else may be read from it.</param>
public sealed record CarShareResponse(string Role, DateOnly? JoinedOn, DateTimeOffset? CodeExpiresAt, string? ShareKey = null);
