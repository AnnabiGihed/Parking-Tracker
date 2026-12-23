using ParkingTracker.Contracts.Features.Accounts;
using Pivot.Framework.Application.Abstractions.Messaging.Commands;

namespace ParkingTracker.Backend.Application.Features.Accounts.Commands.SavePreferences;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Asks to store preferences of the own account (ADR-0043, ADR-0044): each field that is present replaces the stored value,
///              each field that is <see langword="null"/> is left as it is; the last write wins. An older app that omits the consent fields
///              of spot availability (ADR-0045) or of the exact space (ADR-0054) neither switches the consent on nor off.
/// </summary>
/// <param name="AccountId">The identifier of the account, from the subject of the access token.</param>
/// <param name="Language">The two-letter language code, validated before it is stored.</param>
/// <param name="Appearance">The name of the colour scheme, validated before it is stored.</param>
/// <param name="NavigationApp">The name of the navigation app, validated before it is stored.</param>
/// <param name="MapLayers">The map layers, written as a whole.</param>
/// <param name="ShareAvailability">The consent to share spot availability: <see langword="true"/> gives it, <see langword="false"/> withdraws it, <see langword="null"/> leaves it as it is.</param>
/// <param name="AvailabilityNoticeVersion">The version of the privacy notice shown when the consent is given; required with <paramref name="ShareAvailability"/> set to <see langword="true"/>.</param>
/// <param name="ShowAvailabilityLayer">Whether the map shows the layer of recently freed spots: <see langword="null"/> leaves it as it is.</param>
/// <param name="ShareOccupiedSpace">The consent to show the exact space of the car: <see langword="true"/> gives it, <see langword="false"/> withdraws it and frees the space, <see langword="null"/> leaves it as it is.</param>
/// <param name="OccupiedSpaceNoticeVersion">The version of the privacy notice shown when that consent is given; required with <paramref name="ShareOccupiedSpace"/> set to <see langword="true"/>.</param>
public sealed record SavePreferencesCommand(Guid AccountId, string? Language, string? Appearance = null, string? NavigationApp = null, MapLayersDocument? MapLayers = null, bool? ShareAvailability = null, string? AvailabilityNoticeVersion = null, bool? ShowAvailabilityLayer = null, bool? ShareOccupiedSpace = null, string? OccupiedSpaceNoticeVersion = null) : ICommand;
