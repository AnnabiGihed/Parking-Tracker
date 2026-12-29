using System.Text.Json.Serialization;

namespace ParkingTracker.Contracts.Features.ClientConfig;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The configuration the server hands to a signed-in phone (architecture 3.15): the data source mode (always <c>Api</c>, ADR-0043; the field stays because earlier app versions read it),
///              the oldest app version it may run and how old each source may be before its data stops serving a decision. The answer
///              holds nothing that identifies the account.
/// </summary>
/// <param name="DataSourceMode">Kept only for earlier app versions, which read it: the server answers <c>Api</c> for every account. The current app ignores it.</param>
/// <param name="MinimumAppVersion">The oldest app version that may run, as <c>major.minor.build</c>, for example <c>1.0.202</c>.</param>
/// <param name="MaximumAges">The maximum age of each source, in seconds, keyed by the source name (Zones, Spaces, Mailles, AddressPoints, Rules, Works, CarParks, Chargers, CityDocuments, AreaOutlines).</param>
/// <param name="AccountResources"><see langword="true"/> once the server holds the account resources of ADR-0043 (card, places, parking session, preferences); kept only for earlier app versions, which start their move only when they see it. The current app ignores it.</param>
/// <param name="Availability"><see langword="true"/> while the server receives and publishes spot availability (ADR-0045); the phone sends and shows it only then. An answer without the field, from an older server or a kept copy, reads as <see langword="false"/>.</param>
/// <param name="CityDocumentsWanted">The addresses of the City documents the server asks this phone to deliver (ADR-0053), only for an account on the admin allow-list; left out of the answer, and <see langword="null"/>, when nothing is wanted.</param>
/// <param name="OccupiedSpaces"><see langword="true"/> while the server takes and shows occupied parking spaces (ADR-0054); the phone offers the sharing and shows the red points only then. An answer without the field reads as <see langword="false"/>.</param>
/// <param name="CarSharing"><see langword="true"/> while a car can be shared with a second account (ADR-0058); left out of the answer, and read as <see langword="false"/>, otherwise.</param>
public sealed record ClientConfigResponse(string DataSourceMode, string MinimumAppVersion, IReadOnlyDictionary<string, int> MaximumAges, bool AccountResources = false, bool Availability = false,
	[property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<string>? CityDocumentsWanted = null, bool OccupiedSpaces = false,
	[property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool CarSharing = false);
