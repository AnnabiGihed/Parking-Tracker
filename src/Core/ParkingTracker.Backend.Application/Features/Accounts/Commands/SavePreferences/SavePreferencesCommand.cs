using ParkingTracker.Contracts.Features.Accounts;
using Pivot.Framework.Application.Abstractions.Messaging.Commands;

namespace ParkingTracker.Backend.Application.Features.Accounts.Commands.SavePreferences;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Asks to store preferences of the own account (ADR-0043, ADR-0044): each field that is present replaces the stored value,
///              each field that is <see langword="null"/> is left as it is; the last write wins.
/// </summary>
/// <param name="AccountId">The identifier of the account, from the subject of the access token.</param>
/// <param name="Language">The two-letter language code, validated before it is stored.</param>
/// <param name="Appearance">The name of the colour scheme, validated before it is stored.</param>
/// <param name="NavigationApp">The name of the navigation app, validated before it is stored.</param>
/// <param name="MapLayers">The map layers, written as a whole.</param>
public sealed record SavePreferencesCommand(Guid AccountId, string? Language, string? Appearance = null, string? NavigationApp = null, MapLayersDocument? MapLayers = null) : ICommand;
