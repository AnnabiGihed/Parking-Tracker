using ParkingTracker.Contracts.Features.AccountResources;

namespace ParkingTracker.Backend.Application.Features.AccountResources.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The plain document that is encrypted into <c>account_cards</c>: the card and the moment it was last changed. The moment is
///              set by the server on a write.
/// </summary>
/// <param name="Card">The card.</param>
/// <param name="UpdatedAt">When the card was last changed.</param>
public sealed record StoredCard(CardDocument Card, DateTimeOffset UpdatedAt);
