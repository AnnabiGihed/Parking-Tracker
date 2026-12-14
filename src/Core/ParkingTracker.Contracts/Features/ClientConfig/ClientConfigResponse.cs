namespace ParkingTracker.Contracts.Features.ClientConfig;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The configuration the server hands to a signed-in phone (architecture 3.15): where the app reads its parking data from,
///              the oldest app version it may run and how old each source may be before its data stops serving a decision. The answer
///              holds nothing that identifies the account and no flag that says why the mode is what it is.
/// </summary>
/// <param name="DataSourceMode">The data source mode: <c>Upstream</c>, <c>ApiWithUpstreamFallback</c> or <c>Api</c>.</param>
/// <param name="MinimumAppVersion">The oldest app version that may run, as <c>major.minor.build</c>, for example <c>1.0.202</c>.</param>
/// <param name="MaximumAges">The maximum age of each source, in seconds, keyed by the source name (Zones, Spaces, Mailles, AddressPoints, Rules, Works, CarParks, Chargers, CityDocuments, AreaOutlines).</param>
/// <param name="AccountResources"><see langword="true"/> once the server holds the account resources of ADR-0043 (card, places, parking session, preferences); the app starts its move and uses its API stores only when it sees it. A server that predates them omits it, which reads as <see langword="false"/>.</param>
public sealed record ClientConfigResponse(string DataSourceMode, string MinimumAppVersion, IReadOnlyDictionary<string, int> MaximumAges, bool AccountResources = false);
