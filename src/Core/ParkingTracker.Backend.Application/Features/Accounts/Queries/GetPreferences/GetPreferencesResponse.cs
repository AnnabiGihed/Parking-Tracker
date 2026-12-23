using ParkingTracker.Contracts.Features.Accounts;

namespace ParkingTracker.Backend.Application.Features.Accounts.Queries.GetPreferences;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The preferences of an account as they are stored (ADR-0043, ADR-0044); a preference that was never chosen is
///              <see langword="null"/>.
/// </summary>
/// <param name="Language">The two-letter code of the stored language, or <see langword="null"/>.</param>
/// <param name="Appearance">The name of the stored colour scheme, or <see langword="null"/>.</param>
/// <param name="NavigationApp">The name of the stored navigation app, or <see langword="null"/>.</param>
/// <param name="MapLayers">The stored map layers, or <see langword="null"/>.</param>
/// <param name="ShareAvailability">Whether the account consents to share spot availability; <see langword="false"/> until it does.</param>
/// <param name="AvailabilityNoticeVersion">The notice version of the last consent, kept after a withdrawal, or <see langword="null"/>.</param>
/// <param name="ShareAvailabilitySince">The day of the last consent, kept after a withdrawal, or <see langword="null"/>.</param>
/// <param name="ShowAvailabilityLayer">Whether the account shows the layer of recently freed spots; <see langword="false"/> until it does.</param>
/// <param name="ShareOccupiedSpace">Whether the account consents to show the exact space of its car; <see langword="false"/> until it does.</param>
/// <param name="OccupiedSpaceNoticeVersion">The notice version of the last such consent, kept after a withdrawal, or <see langword="null"/>.</param>
/// <param name="ShareOccupiedSpaceSince">The day of the last such consent, kept after a withdrawal, or <see langword="null"/>.</param>
public sealed record GetPreferencesResponse(string? Language, string? Appearance = null, string? NavigationApp = null, MapLayersDocument? MapLayers = null, bool ShareAvailability = false, string? AvailabilityNoticeVersion = null, DateOnly? ShareAvailabilitySince = null, bool ShowAvailabilityLayer = false, bool ShareOccupiedSpace = false, string? OccupiedSpaceNoticeVersion = null, DateOnly? ShareOccupiedSpaceSince = null);
