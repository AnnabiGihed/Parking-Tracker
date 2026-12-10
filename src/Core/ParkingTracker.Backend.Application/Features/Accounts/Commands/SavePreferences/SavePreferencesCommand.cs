using Pivot.Framework.Application.Abstractions.Messaging.Commands;

namespace ParkingTracker.Backend.Application.Features.Accounts.Commands.SavePreferences;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Asks to store the preferences of the own account (ADR-0044), replacing what is stored; the last write wins.
/// </summary>
/// <param name="AccountId">The identifier of the account, from the subject of the access token.</param>
/// <param name="Language">The two-letter language code, validated before it is stored.</param>
public sealed record SavePreferencesCommand(Guid AccountId, string? Language) : ICommand;
