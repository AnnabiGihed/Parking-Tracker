namespace ParkingTracker.Contracts.Features.Accounts;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The preferences of the signed-in account as the API reads and writes them (ADR-0043, ADR-0044): the language the app and
///              the API answers use, the colour scheme, the navigation app and the map layers. On a read, <see langword="null"/> means that
///              the preference was never chosen. On a write a <see langword="null"/> field is left as it is and a present field replaces
///              the stored value; a write that sets nothing is refused.
/// </summary>
/// <param name="Language">The two-letter language code: <c>en</c>, <c>fr</c> or <c>nl</c>.</param>
/// <param name="Appearance">The colour scheme: <c>FollowPhone</c>, <c>Light</c> or <c>Dark</c>.</param>
/// <param name="NavigationApp">The navigation app: <c>Waze</c> or <c>GoogleMaps</c>.</param>
/// <param name="MapLayers">The map layers that are switched on; written as a whole.</param>
public sealed record PreferencesDocument(string? Language, string? Appearance = null, string? NavigationApp = null, MapLayersDocument? MapLayers = null);
