namespace ParkingTracker.Contracts.Features.Accounts;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The preferences of the signed-in account as the API reads and writes them (ADR-0043, ADR-0044): the language the app and
///              the API answers use, the colour scheme, the navigation app and the map layers. On a read, <see langword="null"/> means that
///              the preference was never chosen. On a write a <see langword="null"/> field is left as it is and a present field replaces
///              the stored value; a write that sets nothing is refused. The consent to share spot availability (ADR-0045) follows the same rule:
///              an older app that omits its fields neither switches the consent on nor off.
/// </summary>
/// <param name="Language">The two-letter language code: <c>en</c>, <c>fr</c> or <c>nl</c>.</param>
/// <param name="Appearance">The colour scheme: <c>FollowPhone</c>, <c>Light</c> or <c>Dark</c>.</param>
/// <param name="NavigationApp">The navigation app: <c>Waze</c> or <c>GoogleMaps</c>.</param>
/// <param name="MapLayers">The map layers that are switched on; written as a whole.</param>
/// <param name="ShareAvailability">The consent to share when the account parks and leaves, anonymously per street segment. On a read it is <see langword="false"/> until the account switches it on; on a write, <see langword="null"/> leaves it as it is, <see langword="true"/> gives it (with <paramref name="AvailabilityNoticeVersion"/>) and <see langword="false"/> withdraws it.</param>
/// <param name="AvailabilityNoticeVersion">The version of the privacy notice that was shown when the consent was given. It is required to switch the sharing on; a read gives the version of the last consent, kept after a withdrawal.</param>
/// <param name="ShareAvailabilitySince">The day the consent was last given, or <see langword="null"/> when it never was; kept after a withdrawal. It is read only: a write ignores it, because the server sets it.</param>
/// <param name="ShowAvailabilityLayer">Whether the map shows the layer of recently freed spots. On a read it is <see langword="false"/> until the account switches it on; on a write, <see langword="null"/> leaves it as it is.</param>
/// <param name="ShareOccupiedSpace">The separate consent to show the exact space of the parked car to every signed-in user (ADR-0054). On a read it is <see langword="false"/> until the account switches it on; on a write, <see langword="null"/> leaves it as it is, <see langword="true"/> gives it (with <paramref name="OccupiedSpaceNoticeVersion"/>) and <see langword="false"/> withdraws it and frees the space.</param>
/// <param name="OccupiedSpaceNoticeVersion">The version of the privacy notice that was shown when that consent was given; only a current version is accepted. A read gives the version of the last consent, kept after a withdrawal.</param>
/// <param name="ShareOccupiedSpaceSince">The day that consent was last given, or <see langword="null"/> when it never was; kept after a withdrawal. It is read only: a write ignores it, because the server sets it.</param>
public sealed record PreferencesDocument(string? Language, string? Appearance = null, string? NavigationApp = null, MapLayersDocument? MapLayers = null, bool? ShareAvailability = null, string? AvailabilityNoticeVersion = null, DateOnly? ShareAvailabilitySince = null, bool? ShowAvailabilityLayer = null, bool? ShareOccupiedSpace = null, string? OccupiedSpaceNoticeVersion = null, DateOnly? ShareOccupiedSpaceSince = null);
